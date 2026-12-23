using Wildfire.Core;
using Wildfire.Timberborn.Qa;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireSystem : IDisposable, ITimberbornQaWorld
{
    private readonly TimberbornFireCellMapper _cellMapper;
    private readonly ITimberbornFireSimulatorFactory? _simulatorFactory;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly TimberbornFireDeltaConsumer _deltaConsumer;
    private IGpuFireSimulator? _fireSimulator;
    private FireGrid? _grid;
    private TimberbornImportedFieldTarget[] _importedTargets = Array.Empty<TimberbornImportedFieldTarget>();
    private int _registeredChangeCountSinceLastDispatch;
    private Func<TimberbornOwnedStepDelivery?>? _ownedDispatch;
    internal ITimberbornFireDispatchHost? HostDispatch { get; set; }
    internal Action? PrepareNativeInputs { get; set; }

    // Only a request for a test controller attaches it. Status reports and
    // ordinary player inputs run on worlds that never make such a request.
    internal TimberbornQaController? ActiveQa { get; private set; }
    public TimberbornQaController Qa => ActiveQa ??= new(this, _logSink);

    private TimberbornSustainedIgnitionScheduler? _sustainedIgnition;
    public TimberbornSustainedIgnitionScheduler SustainedIgnition => _sustainedIgnition ??= new(this, _logSink);
    private TimberbornContaminationFireConsequenceSummary _contaminationFireSummary =
        TimberbornContaminationFireConsequenceSummary.Empty;
    public TimberbornFireSystem(IGpuFireSimulator fireSimulator)
        : this(fireSimulator, new TimberbornFireCellMapper(), NullTimberbornFireLogSink.Instance)
    {
    }

    public TimberbornFireSystem(IGpuFireSimulator fireSimulator, TimberbornFireCellMapper cellMapper)
        : this(fireSimulator, cellMapper, NullTimberbornFireLogSink.Instance)
    {
    }

    public TimberbornFireSystem(
        IGpuFireSimulator fireSimulator,
        TimberbornFireCellMapper cellMapper,
        ITimberbornFireLogSink logSink,
        TimberbornFireDeltaConsumerSinks? deltaConsumerSinks = null)
    {
        if (fireSimulator is null)
        {
            throw new ArgumentNullException(nameof(fireSimulator));
        }

        if (cellMapper is null)
        {
            throw new ArgumentNullException(nameof(cellMapper));
        }

        if (logSink is null)
        {
            throw new ArgumentNullException(nameof(logSink));
        }

        _fireSimulator = fireSimulator;
        _grid = new FireGrid(fireSimulator.Width, fireSimulator.Height, fireSimulator.Depth);
        _cellMapper = cellMapper;
        _logSink = logSink;
        _deltaConsumer = new TimberbornFireDeltaConsumer(logSink, deltaConsumerSinks ?? TimberbornFireDeltaConsumerSinks.Null);
        LastTick = 0;
        LastDeltaCount = 0;
        _logSink.Info(
            $"wildfire_timberborn_simulator_attached width={fireSimulator.Width} height={fireSimulator.Height} depth={fireSimulator.Depth}");
    }

    public TimberbornFireSystem(ITimberbornFireSimulatorFactory simulatorFactory)
        : this(simulatorFactory, new TimberbornFireCellMapper(), NullTimberbornFireLogSink.Instance)
    {
    }

    public TimberbornFireSystem(
        ITimberbornFireSimulatorFactory simulatorFactory,
        TimberbornFireCellMapper cellMapper,
        ITimberbornFireLogSink logSink,
        TimberbornFireDeltaConsumerSinks? deltaConsumerSinks = null)
    {
        if (simulatorFactory is null)
        {
            throw new ArgumentNullException(nameof(simulatorFactory));
        }

        if (cellMapper is null)
        {
            throw new ArgumentNullException(nameof(cellMapper));
        }

        if (logSink is null)
        {
            throw new ArgumentNullException(nameof(logSink));
        }

        _simulatorFactory = simulatorFactory;
        _cellMapper = cellMapper;
        _logSink = logSink;
        _deltaConsumer = new TimberbornFireDeltaConsumer(logSink, deltaConsumerSinks ?? TimberbornFireDeltaConsumerSinks.Null);
    }

    public bool IsInitialized => _fireSimulator is not null;

    public IGpuFireSimulator? Simulator => _fireSimulator;

    public int? Width => _fireSimulator?.Width;

    public int? Height => _fireSimulator?.Height;

    public int? Depth => _fireSimulator?.Depth;

    public int RegisteredChangeCountSinceLastDispatch => _registeredChangeCountSinceLastDispatch;

    public uint? LastTick { get; private set; }

    public int? LastDeltaCount { get; private set; }

    public TimberbornFireDeltaConsumerSummary LastDeltaConsumerSummary => _deltaConsumer.LastSummary;

    // Callbacks can observe the new cells before the step summary is published.
    internal int DebugVisualCellCount => _deltaConsumer.DebugVisualCells.Count;

    public uint LastPositiveWaterChangedTick => _deltaConsumer.LastPositiveWaterChangedTick;

    public int LastPositiveWaterChangedCount => _deltaConsumer.LastPositiveWaterChangedCount;

    public uint LastPositiveBuildingBurnoutAppliedTick => _deltaConsumer.LastPositiveBuildingBurnoutAppliedTick;

    public int LastPositiveBuildingBurnoutAppliedCount => _deltaConsumer.LastPositiveBuildingBurnoutAppliedCount;

    public uint LastPositiveBurnDamageAppliedTick => _deltaConsumer.LastPositiveBurnDamageAppliedTick;

    public int LastPositiveBurnDamageAppliedTargetCount => _deltaConsumer.LastPositiveBurnDamageAppliedTargetCount;

    public int LastPositiveBurnDamageTotalDamageApplied => _deltaConsumer.LastPositiveBurnDamageTotalDamageApplied;

    public uint LastPositiveStructureBurnDamageRollbackTick =>
        _deltaConsumer.LastPositiveStructureBurnDamageRollbackTick;

    public int LastPositiveStructureBurnDamageRollbackUnfinishedStageCount =>
        _deltaConsumer.LastPositiveStructureBurnDamageRollbackUnfinishedStageCount;

    public int LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount =>
        _deltaConsumer.LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount;


    public int LastPositiveStructureBurnDamageRollbackTotalDamageApplied =>
        _deltaConsumer.LastPositiveStructureBurnDamageRollbackTotalDamageApplied;

    public TimberbornGpuVisualFieldSurfaceState VisualFieldSurfaceState =>
        (_fireSimulator as ITimberbornGpuVisualFieldStateProvider)?.VisualFieldSurfaceState ??
        TimberbornGpuVisualFieldSurfaceState.Unbound;

    public TimberbornContaminationFireConsequenceSummary ContaminationFireSummary => _contaminationFireSummary;

    public IReadOnlyList<TimberbornImportedFieldTarget> ImportedTargets => _importedTargets;

    public int LastPersistentRestoreNoLiveFuelCellsCleared { get; private set; }

    public bool TryApplyPreset(TimberbornFireSimParameterPreset preset)
    {
        if (preset.SustainedIgnitionDispatchTicks <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(preset), "Sustained ignition duration must be positive.");
        }

        if (_fireSimulator is not ITimberbornConfigurableFireSimParameters configurable)
        {
            return false;
        }

        configurable.UpdateParameters(preset.Parameters);
        SustainedIgnition.DurationTicks = preset.SustainedIgnitionDispatchTicks;
        return true;
    }

    public IReadOnlyList<uint>? ReadTransportFields()
    {
        if (_fireSimulator is null)
        {
            return null;
        }

        if (_fireSimulator is not ITimberbornTransportFieldReader transportReader)
        {
            throw new InvalidOperationException("The initialized fire simulator does not support transport field observations.");
        }

        return transportReader.ReadTransportFields();
    }

    public TimberbornFireSimPersistenceSnapshot? CapturePersistentFireSimState()
    {
        return _fireSimulator is ITimberbornFireSimPersistenceState persistenceState
            ? persistenceState.CaptureFireSimState()
            : null;
    }

    internal static TimberbornFireSystem CreateOwned(IGpuFireSimulator simulator,
        Func<TimberbornOwnedStepDelivery?> dispatch, ITimberbornFireLogSink log,
        TimberbornFireDeltaConsumerSinks sinks)
    {
        if (dispatch is null) throw new ArgumentNullException(nameof(dispatch));
        if (simulator is not IFireSimSnapshotSimulator snapshots ||
            snapshots.SnapshotCapability != FireSimSnapshotCapability.CompleteMaterialHistory)
            throw new ArgumentException("Owned runtime attachment requires complete saved material authority.");
        var saved = FireSimSnapshotValidation.ValidateAndClone(snapshots.CaptureSnapshot());
        if (saved.Grid != new FireGrid(simulator.Width, simulator.Height, simulator.Depth))
            throw new ArgumentException("Owned simulator snapshot belongs to a different grid.");
        return new TimberbornFireSystem(simulator, new TimberbornFireCellMapper(), log, sinks)
        {
            _ownedDispatch = dispatch,
            LastTick = saved.Tick,
        };
    }

    public GpuFireStepResult Tick()
    {
        if (_ownedDispatch is not null && HostDispatch is null)
            throw new InvalidOperationException("Owned runtime dispatch requires a native save guard.");
        return TickStep(resourceStep: null);
    }

    // Explicit resource admissions must publish the same native consequences and tick state.
    internal GpuFireStepResult TickResourceStep(Func<GpuFireStepResult> dispatch)
    {
        if (dispatch is null) throw new ArgumentNullException(nameof(dispatch));
        if (_ownedDispatch is not null)
            throw new InvalidOperationException("Explicit resource steps cannot bypass owned material reconciliation.");
        return TickStep(dispatch);
    }

    private GpuFireStepResult TickStep(Func<GpuFireStepResult>? resourceStep)
    {
        var host = HostDispatch;
        host?.ThrowIfStepUnsafe();
        _ = RequireSimulator();

        var profile = new TimberbornStepProfile();
        profile.StartPreparation();
        PrepareInputs();
        profile.StartDispatch(_logSink, _registeredChangeCountSinceLastDispatch);

        bool stepReturned = false;
        try
        {
            var completed = Dispatch(resourceStep);
            stepReturned = true;
            profile.EndDispatch();
            Deliver(completed);
            profile.EndDelivery(_logSink, completed.Step);
            return completed.Step;
        }
        catch (Exception exception)
        {
            // Even a later observational failure prevents Runtime's remaining native followups.
            if (stepReturned || exception is FireSimStepInputException
                { Outcome: FireSimStepInputOutcome.Committed or FireSimStepInputOutcome.Indeterminate })
                host?.InvalidateIncompleteDispatch();
            try
            {
                _logSink.Warning($"wildfire_timberborn_dispatch_failed message=\"{exception.Message}\"");
            }
            catch
            {
                // Diagnostics cannot replace the original step/delivery failure.
            }
            throw;
        }
    }

    private void PrepareInputs()
    {
        PrepareNativeInputs?.Invoke();
        var qa = ActiveQa;
        qa?.BeforeHeatRepeat();
        var repeatedSource = _sustainedIgnition?.QueueRepeatIfIdle();
        qa?.AfterHeatRepeat(repeatedSource);
    }

    private readonly record struct RuntimeStep(GpuFireStepResult Step, TimberbornOwnedStepDelivery? Owned);

    private RuntimeStep Dispatch(Func<GpuFireStepResult>? resourceStep)
    {
        if (_ownedDispatch is { } owned)
        {
            var delivery = owned() ?? throw new FireSimStepInputException(FireSimStepInputOutcome.NotApplied,
                new InvalidOperationException("Owned material handoff was deferred before execution."));
            return new(delivery.Step, delivery);
        }

        if (resourceStep is not null) return new(resourceStep(), null);
        var step = HostDispatch is { } host ? host.Tick() : RequireSimulator().Tick();
        return new(step, null);
    }

    private void Deliver(RuntimeStep completed)
    {
        var step = completed.Step;
        _registeredChangeCountSinceLastDispatch = 0;
        LastTick = step.Tick;
        LastDeltaCount = step.Deltas.Count;
        if (completed.Owned is { } owned) _deltaConsumer.ConsumeOwned(owned);
        else _deltaConsumer.Consume(step.Tick, step.ReadDeltas());
        ActiveQa?.AfterTick(step);
    }

    public void RegisterHeat(int cellIndex, byte heat)
    {
        RegisterChange(new FireSimChange(CellIndex: cellIndex, AddHeat: heat), "heat");
    }

    public void RegisterChange(FireSimChange change)
    {
        RegisterChange(change, "external");
    }

    public void RegisterChange(FireSimChange change, string source, bool shouldLog = true)
    {
        // Planning and save capture read the queue before the GPU upload.
        FireSimGpuProtocol.ValidateIgnition(change);
        RequireSimulator().RegisterChange(change);
        _registeredChangeCountSinceLastDispatch++;
        if (shouldLog)
        {
            LogRegisteredChanges(source, 1);
        }
    }

    public int RegisterSustainedIgnitionChanges(IEnumerable<FireSimChange> changes, string source)
    {
        return SustainedIgnition.Queue(changes, source);
    }

    public void LogRegisteredChanges(string source, int count)
    {
        _logSink.Info(
            $"wildfire_timberborn_changes_registered source={source} count={count} pending_changes={_registeredChangeCountSinceLastDispatch}");
    }

    public void RegisterMappedCellChanges(FireGrid grid, IEnumerable<TimberbornCellSource> sources)
    {
        if (sources is null)
        {
            throw new ArgumentNullException(nameof(sources));
        }
        RequireMatchingGrid(grid);

        var changes = _cellMapper.CreateSetCellChanges(grid, sources);
        foreach (var change in changes) RegisterChange(change, "mapped_cell", shouldLog: false);
        LogRegisteredChanges("mapped_cell", changes.Count);
    }

    public void RegisterMappedCellChanges(IEnumerable<TimberbornCellSource> sources)
    {
        RegisterMappedCellChanges(RequireGrid(), sources);
    }

    public FireGrid RequireInitializedGrid()
    {
        return RequireGrid();
    }

    public IDisposable Subscribe(IFireSimListener listener)
    {
        return RequireSimulator().Subscribe(listener);
    }

    private IGpuFireSimulator RequireSimulator()
    {
        return _fireSimulator ??
            throw new InvalidOperationException("Timberborn fire system must be initialized before dispatching or registering changes.");
    }

    public void Dispose()
    {
        try
        {
            DisposeSimulator();
        }
        finally
        {
            _ownedDispatch = null;
            HostDispatch = null;
            PrepareNativeInputs = null;
        }
    }

    private void DisposeSimulator()
    {
        // Only the owned session releases its backend. Detach before calling
        // external disposal code so a failure or retry cannot release it twice.
        var ownedHere = _ownedDispatch is null ? _fireSimulator as IDisposable : null;
        _fireSimulator = null;
        _sustainedIgnition?.Reset();
        ActiveQa?.Reset();
        ownedHere?.Dispose();
    }

    private FireGrid RequireGrid()
    {
        return _grid ??
            throw new InvalidOperationException("Timberborn fire system must be initialized before mapping cell changes without an explicit grid.");
    }

    private void RequireMatchingGrid(FireGrid grid)
    {
        IGpuFireSimulator fireSimulator = RequireSimulator();

        if (grid.Width != fireSimulator.Width || grid.Height != fireSimulator.Height || grid.Depth != fireSimulator.Depth)
        {
            throw new ArgumentException(
                $"Mapped cell grid {grid.Width}x{grid.Height}x{grid.Depth} must match simulator grid " +
                $"{fireSimulator.Width}x{fireSimulator.Height}x{fireSimulator.Depth}.",
                nameof(grid));
        }
    }
}

public interface ITimberbornFireSimulatorFactory
{
    IGpuFireSimulator Create(
        FireGrid grid,
        ReadOnlySpan<ushort> initialCells,
        ReadOnlySpan<WildfireMaterialField> materialFields);
}
