using Wildfire.Core;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Resources;

/// <summary>Pending jobs remain in native executors. Only one resource conversion enters an owned synchronous GPU step.</summary>
public sealed class NativeResourceCoordinator : INativeResourceMutationGuard, ITimberbornFireDispatchHost
{
    // Native callbacks may register or remove actors. Each pass keeps the
    // membership it started with, including across a nested registration.
    private sealed class Participants<T>
    {
        private readonly List<T> _members = new();
        private T[]? _snapshot;
        public T[] Snapshot => _snapshot ??= _members.ToArray();
        public void Add(T member) { _members.Add(member); _snapshot = null; }
        public void Remove(T member) { if (_members.Remove(member)) _snapshot = null; }
    }

    private readonly Participants<INativeWaterApplicationProducer> _waterResponders = new();
    private readonly Participants<FertilizerExecutor> _fertilizers = new();
    internal void Register(FertilizerExecutor executor) => _fertilizers.Add(executor);
    internal void Unregister(FertilizerExecutor executor) => _fertilizers.Remove(executor);
    private IFireSimAshCollectionSimulator? _simulator;
    private readonly Participants<AshHarvestExecutor> _harvesters = new();
    internal PendingWaterReturns WaterReturns { get; } = new();
    private readonly AshTripSurvey _trips = new();
    private readonly NativeResourceStepScheduler _scheduler = new();
    private INativeAshWashoutProducer? _washout;
    internal void Register(INativeAshWashoutProducer producer)
    {
        if (_washout is not null) throw new InvalidOperationException("Only one native ash washout producer may own this world.");
        _washout = producer;
    }
    internal void Unregister(INativeAshWashoutProducer producer)
    {
        if (ReferenceEquals(_washout, producer)) _washout = null;
    }
    internal string DescribeAshWashout() => _washout?.DescribeState() ?? "automatic_washout=unregistered";
    internal bool RequiresSettledWater => _washout?.RequiresSettledWindow ?? false;
    // Rebuild on demand from the same native executors that resume after load.
    // Two workers can choose a job during the same simulation step.
    internal AshTripSurvey ReadAshTrips()
    {
        _trips.Clear();
        foreach (var worker in _harvesters.Snapshot) worker.ReportTrip(_trips);
        return _trips;
    }

    public void Register(AshHarvestExecutor executor) => _harvesters.Add(executor);
    public void Unregister(AshHarvestExecutor executor) => _harvesters.Remove(executor);
    private readonly NativeResourceTransaction _transaction = new();
    public long FieldRevision { get; private set; }
    public bool IsIndeterminate => _transaction.IsIndeterminate;
    internal event Action<int>? FertilizerApplied;
    public FireSimAshCollectionReceipt? LastAshReceipt { get; private set; }

    internal IReadOnlyList<INativeWaterApplicationProducer> WaterResponders => _waterResponders.Snapshot;
    internal void Register(INativeWaterApplicationProducer executor) => _waterResponders.Add(executor);
    internal void Unregister(INativeWaterApplicationProducer executor) => _waterResponders.Remove(executor);

    // The native water-credit boundary calls this after its credit guard exits, before parallel water starts.
    // Each collector revalidates actual arrival and owns its own source-to-inventory conversion guard.
    internal void CollectNaturalWater()
    {
        _transaction.ThrowIfOperationUnsafe();
        foreach (var responder in _waterResponders.Snapshot)
            if (responder is INativeNaturalWaterCollector collector) collector.TryCollectPendingWater();
    }

    public void Attach(IGpuFireSimulator simulator)
    {
        ThrowIfSaveUnsafe();
        _simulator = simulator as IFireSimAshCollectionSimulator ??
            throw new InvalidOperationException("Native resource conversion requires simulator support for committed water inputs and ash receipts.");
    }

    public GpuFireStepResult Tick()
    {
        try { return TickCore(); }
        finally { FieldRevision++; }
    }

    private GpuFireStepResult TickCore()
    {
        _transaction.ThrowIfOperationUnsafe();
        var simulator = _simulator ?? throw new InvalidOperationException("Resource simulator has not been attached.");
        return TryTickCore(simulator, () => simulator.Tick())!.Value;
    }

    private GpuFireStepResult? TryTickCore(IFireSimAshCollectionSimulator simulator, Func<GpuFireStepResult?> ordinaryTick)
    {
        LastAshReceipt = null;
        return _scheduler.TryTick(kind => kind switch
        {
            NativeResourceProducerKind.Water => TryWater(simulator),
            NativeResourceProducerKind.AshCollection => TryAsh(simulator),
            NativeResourceProducerKind.FertilizerApplication => TryFertilizer(simulator),
            NativeResourceProducerKind.AshWashout => TryScheduledWashout(simulator),
            _ => throw new InvalidOperationException("Unknown native resource producer."),
        }, ordinaryTick);
    }

    internal GpuFireStepResult? TickWithMaterialHandoff(IFireSimMaterialResourceHandoffSimulator simulator,
        FireSimMaterialHandoffBatch batch, Action<FireSimMaterialHandoffReceipt> commit)
    {
        RequireAttachedSimulator(simulator);
        var combined = new NativeMaterialResourceStep(simulator, batch, commit);
        try
        {
            return TryTickCore(combined, () => _transaction.TryHandoffMaterial(simulator, batch, commit));
        }
        finally { FieldRevision++; }
    }

    // Keep receipt closures behind the successful preparation. Capturing an
    // out variable in the loop allocates even for each idle beaver.
    private NativeResourceAttempt TryWater(IFireSimAshCollectionSimulator simulator)
    {
        foreach (var responder in _waterResponders.Snapshot)
            if (responder.TryPrepareApplication(out var input, out var commit))
                return Deliver(simulator, input, commit);
        return default;
    }

    private NativeResourceAttempt Deliver(IFireSimAshCollectionSimulator simulator, FireSimChange input, Action commit) =>
        new(true, _transaction.TryDeliver(simulator, input, () =>
        {
            commit();
            _scheduler.Completed(NativeResourceProducerKind.Water);
        }));

    private NativeResourceAttempt TryAsh(IFireSimAshCollectionSimulator simulator)
    {
        foreach (var harvester in _harvesters.Snapshot)
            if (harvester.TryPrepareCollection(out var input, out var commit))
                return Collect(simulator, input, commit);
        return default;
    }

    private NativeResourceAttempt Collect(IFireSimAshCollectionSimulator simulator, FireSimAshCollectionInput input,
        Action<FireSimAshCollectionReceipt> commit) =>
        new(true, _transaction.TryCollectAsh(simulator, input, receipt =>
        {
            commit(receipt);
            LastAshReceipt = receipt;
            _scheduler.Completed(NativeResourceProducerKind.AshCollection);
        }));

    private NativeResourceAttempt TryFertilizer(IFireSimAshCollectionSimulator simulator)
    {
        foreach (var executor in _fertilizers.Snapshot)
            if (executor.TryPrepareApplication(out var input, out var accepted, out var rejected))
                return Fertilize(simulator, input, accepted, rejected);
        return default;
    }

    private NativeResourceAttempt Fertilize(IFireSimAshCollectionSimulator simulator, FireSimAshApplicationInput input,
        Action<FireSimAshApplicationReceipt> accepted, Action<FireSimAshApplicationReceipt> rejected)
    {
        var application = simulator as IFireSimAshApplicationSimulator ??
            throw new InvalidOperationException("The attached world simulator lacks conditional ash application support.");
        var result = _transaction.TryApplyCleanAsh(application, input,
            receipt =>
            {
                accepted(receipt);
                FertilizerApplied?.Invoke(receipt.CellIndex);
                _scheduler.Completed(NativeResourceProducerKind.FertilizerApplication);
            },
            receipt => { rejected(receipt); _scheduler.Completed(NativeResourceProducerKind.FertilizerApplication); });
        return new(true, result?.Step);
    }

    private NativeResourceAttempt TryScheduledWashout(IFireSimAshCollectionSimulator simulator)
    {
        if (_washout is null || !_washout.TryPrepareWashout(out var input, out var commit)) return default;
        var washout = simulator as IFireSimAshWashoutSimulator ??
            throw new InvalidOperationException("The attached simulator lacks receipted ash washout.");
        return new(true, _transaction.TryWashOutAsh(washout, input, receipt =>
        {
            commit(receipt);
            _scheduler.Completed(NativeResourceProducerKind.AshWashout);
        }));
    }

    internal FireSimAshApplicationStepResult? TryApplyCleanAsh(FireSimAshApplicationInput input,
        Action<FireSimAshApplicationReceipt> commitApplication)
    {
        _transaction.ThrowIfOperationUnsafe();
        var simulator = _simulator as IFireSimAshApplicationSimulator ??
            throw new InvalidOperationException("The attached world simulator lacks conditional ash application support.");
        return _transaction.TryApplyCleanAsh(simulator, input, commitApplication);
    }

    public void RequireAshApplicationCommit() => _transaction.RequireAshApplicationCommit();

    internal GpuFireStepResult? TryWashOutAsh(FireSimAshWashoutInput input, Action<FireSimAshWashoutReceipt> commit)
    {
        _transaction.ThrowIfOperationUnsafe();
        var simulator = _simulator as IFireSimAshWashoutSimulator ??
            throw new InvalidOperationException("The attached simulator lacks receipted ash washout.");
        try { return _transaction.TryWashOutAsh(simulator, input, commit); }
        finally { FieldRevision++; }
    }

    public T CaptureAtRest<T>(Func<T> capture) => _transaction.CaptureAtRest(capture);

    internal object? DispatchCapture => _transaction.DispatchCapture;

    internal T CaptureDuringDispatch<T>(Func<T> capture) => _transaction.CaptureDuringDispatch(capture);

    internal void RequireAttachedSimulator(IGpuFireSimulator simulator)
    {
        _transaction.RequireDispatchInProgress();
        if (!ReferenceEquals(_simulator, simulator))
            throw new InvalidOperationException("Owned advancement requires the coordinator's attached simulator.");
    }

    public void TransferInventory(Action transfer) => _transaction.TransferInventory(transfer);

    public void ThrowIfSaveUnsafe() => _transaction.ThrowIfSaveUnsafe();

    void ITimberbornFireDispatchHost.ThrowIfStepUnsafe() => _transaction.ThrowIfOperationUnsafe();

    internal void ExcludeSavesDuringDispatch(Action dispatch) => _transaction.ExcludeSavesDuringDispatch(dispatch);

    internal void RequireDispatchInProgress() => _transaction.RequireDispatchInProgress();

    // A known step without complete host consequences uses the same irreversible session poison.
    public void InvalidateIncompleteDispatch() => _transaction.InvalidateAfterLifecycleFailure();

    public void InvalidateAfterLifecycleFailure() => _transaction.InvalidateAfterLifecycleFailure();

    // Called only by actual world load/unload. Disabling/reinitializing fire must never clear poison.
    public void ResetForWorldLoad()
    {
        _transaction.ResetForWorldLoad();
        _simulator = null;
        _scheduler.ResetForWorldLoad();
        LastAshReceipt = null;
    }
}
