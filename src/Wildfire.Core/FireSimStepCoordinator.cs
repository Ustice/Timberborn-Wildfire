namespace Wildfire.Core;

public interface IFireSimStepBackend
{
    void ResetDeltaCounter(uint tick);
    void ApplyExternalChanges(uint tick, FireSimChange[] changes);
    void Simulate(uint tick);
    CellDelta[] ReadDeltas(uint tick);
    void SwapBuffers(uint tick);
}

public sealed partial class FireSimStepCoordinator
{
    private readonly int _cellCount;
    private readonly int _changeCapacity;
    private readonly FireSimChangeQueue _changes = new();
    private readonly List<IFireSimListener> _listeners = new();
    private bool _isTicking;
    private enum SnapshotPhase { Idle, Reading, Planning }
    private SnapshotPhase _snapshotPhase;
    private bool _stateUncertain;
    private bool _hasStarted;
    private readonly FireSimMaterialHandoffSession _material;

    public FireSimStepCoordinator(int cellCount, int changeCapacity, IReadOnlyList<FireSimMaterialIdentity>? initialMaterial = null)
    {
        if (cellCount <= 0 || changeCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(changeCapacity), "Grid and change capacities must be positive.");
        }

        _cellCount = cellCount;
        _changeCapacity = changeCapacity;
        _material = new(cellCount, initialMaterial);
    }

    public uint CurrentTick { get; private set; }
    public int PendingChangeCount => _changes.Count;
    public int ListenerCount => _listeners.Count;
    public int LastIgnoredChangeCount { get; private set; }
    public int LastUploadedChangeCount { get; private set; }

    public void RegisterChange(FireSimChange change)
    {
        // Flood observations can arrive after planning. Damage listeners can
        // queue the next fire after a successful swap. Neither edits the GPU.
        // Invalidate all published views even when the private replay survives.
        var candidate = change.SetWater.HasValue ? _restPlan : null;
        var active = _activePlan?.Backend.ReportsInputs == true ? _activePlan : null;
        var completed = _activeResult;
        InvalidateSettledField();
        RejectUnacknowledgedInput(change);
        _changes.Add(change);
        _restPlan = candidate;
        _activePlan = active;
        _activeResult = completed;
    }

    // Never split lift and drop over two ticks or overtake a decay edit.
    public bool CanQueueAshMoves(int count) => count > 0 &&
        count <= (_changeCapacity - _changes.Count) / 2 && !_changes.HasAshWrites();

    public void RestoreTick(uint tick)
    {
        InvalidateSettledField();
        ClearAirOffers();
        CurrentTick = tick;
    }

    public GpuFireStepResult Tick(IFireSimStepBackend backend)
    {
        ValidateBackend(backend);
        FireSimChangeQueue.Batch batch = _changes.PrepareBatch(_cellCount, _changeCapacity);
        return RunStep(backend, batch, batch.Changes, commitInput: null,
            cold: batch.Changes.Length == 0 ? null : PlanColdEdit(backend, batch, null));
    }

    public GpuFireStepResult? TryTickWithInput(IFireSimStepBackend backend, FireSimChange input, Action commitInput)
    {
        RejectUnacknowledgedInput(input);
        return TryTickWithInputCore(backend, input, commitInput);
    }

    public GpuFireStepResult? TryCollectAsh(IFireSimAshCollectionBackend backend, FireSimAshCollectionInput input,
        Action<FireSimAshCollectionReceipt> commitCollection)
    {
        if (input.CellIndex < 0 || input.CellIndex >= _cellCount)
            throw new ArgumentOutOfRangeException(nameof(input), "Collection must address a cell in this grid.");
        if (commitCollection is null) throw new ArgumentNullException(nameof(commitCollection));
        var change = input.Change;
        FireSimGpuProtocol.EncodeChange(change); // Reject range errors before admission.
        return TryTickWithInputCore(backend, change, () => commitCollection(
            FireSimGpuProtocol.DecodeCollectionReceipt(backend.ReadAppliedChange(LastUploadedChangeCount - 1), input)));
    }

    /// <summary>Read-only UI check. Never attribute an old occupant's fuel to a new body.</summary>
    public bool OwnsSettledCell(int index, FireSimMaterialIdentity identity) =>
        !_isTicking && _snapshotPhase == SnapshotPhase.Idle && !_stateUncertain && _completeMaterialHistory &&
        _material.OwnsCell(index, identity);

    public bool IsSlotKnown(FireSimMaterialIdentity identity)
    {
        // The planner compares the validated copy against live material authority.
        if (_snapshotPhase != SnapshotPhase.Planning) ThrowIfSnapshotInProgress();
        if (_isTicking || _stateUncertain || !_completeMaterialHistory)
            throw new InvalidOperationException("Material authority is unavailable, changing, or indeterminate.");
        return _material.IsSlotKnown(identity);
    }

    public bool TryGetMaterialArchive(FireSimMaterialIdentity identity, out FireSimMaterialArchive archive) =>
        _material.TryGetArchive(identity, out archive);

    public GpuFireStepResult? TryHandoffMaterial(IFireSimMaterialHandoffBackend backend, FireSimMaterialHandoffBatch batch,
        Action<FireSimMaterialHandoffReceipt> commit) => TryHandoffCore(backend, batch, commit, null, null);

    private GpuFireStepResult? TryHandoffCore(IFireSimMaterialHandoffBackend backend, FireSimMaterialHandoffBatch batch,
        Action<FireSimMaterialHandoffReceipt> commit, FireSimChange? input, Action? commitInput)
    {
        ValidateBackend(backend);
        if (commit is null) throw new ArgumentNullException(nameof(commit));
        if (!_material.Prepare(batch, backend.MaterialHandoffCapacity)) return null;
        // Material control cannot overtake an older queued command or require simulating
        // a retired owner to drain the ordinary upload budget first.
        FireSimChangeQueue.Batch queued = _changes.PrepareBatch(_cellCount, int.MaxValue);
        var changes = new FireSimChange[checked(queued.Changes.Length + (input.HasValue ? 2 : 1))];
        queued.Changes.CopyTo(changes, 0);
        changes[queued.Changes.Length] = new FireSimChange(0, MaterialHandoff: batch);
        if (input is { } resource) changes[changes.Length - 1] = resource;
        FireSimGpuProtocol.ValidateStepBufferCapacity(_cellCount, changes.Length);
        foreach (var change in changes) FireSimGpuProtocol.EncodeChange(change);
        var cold = input is null ? PlanColdEdit(backend, queued, batch) : null;
        var transfer = new MaterialTransfer(backend, batch);
        return RunStep(backend, queued, changes, () =>
        {
            var receipt = transfer.Receipt;
            if (cold is not null) ApplyMaterial(cold.Field, receipt, stationary: true);
            _material.Commit(batch, receipt);
            if (cold is not null) CompleteColdEdit(cold, receipt.Cells, receipt.Accepted ? batch : null);
            commit(receipt);
            if (commitInput is not null)
            {
                if (!receipt.Accepted)
                    throw new InvalidOperationException("A rejected material handoff cannot authorize the paired native resource commit.");
                commitInput();
            }
        }, transfer, cold);
    }

    private static void RejectUnacknowledgedInput(FireSimChange change)
    {
        if (change.WashOutAsh.HasValue)
            throw new ArgumentException("Ash washout requires TryWashOutAsh and its GPU receipt.", nameof(change));
        if (change.MaterialHandoff is not null)
            throw new ArgumentException("Material handoff requires acknowledged batch admission.", nameof(change));
        if (change.ApplyCleanAshLimit.HasValue)
            throw new ArgumentException("Clean ash application requires TryApplyCleanAsh and its GPU receipt.", nameof(change));
        if (change.CollectAsh.HasValue)
            throw new ArgumentException("Ash collection requires TryCollectAsh and its GPU receipt.", nameof(change));
    }

    private GpuFireStepResult? TryTickWithInputCore(IFireSimStepBackend backend, FireSimChange input, Action commitInput)
    {
        ValidateBackend(backend);
        if (commitInput is null)
        {
            throw new ArgumentNullException(nameof(commitInput));
        }

        if (input.CellIndex < 0 || input.CellIndex >= _cellCount)
        {
            throw new ArgumentOutOfRangeException(nameof(input), "Step input must address a cell in this grid.");
        }

        FireSimChangeQueue.Batch batch = _changes.PrepareBatch(_cellCount, _changeCapacity);
        if (batch.Changes.Length == _changeCapacity)
        {
            return null;
        }

        FireSimChange[] changes = new FireSimChange[batch.Changes.Length + 1];
        batch.Changes.CopyTo(changes, 0);
        changes[changes.Length - 1] = input;
        return RunStep(backend, batch, changes, commitInput);
    }

    private void ValidateBackend(IFireSimStepBackend backend)
    {
        if (backend is null)
        {
            throw new ArgumentNullException(nameof(backend));
        }

        ThrowIfSnapshotInProgress();
        if (_stateUncertain) throw new InvalidOperationException("Simulator state is indeterminate; load a complete snapshot before further simulation.");
        if (_isTicking)
        {
            throw new InvalidOperationException("A simulator step cannot reenter another step.");
        }
    }

    private GpuFireStepResult RunStep(
        IFireSimStepBackend backend, FireSimChangeQueue.Batch batch, FireSimChange[] changes,
        Action? commitInput, MaterialTransfer? transfer = null, ColdEdit? cold = null)
    {
        var air = PrepareAir(ref changes, cold is null && batch.Changes.Length == _changes.Count);
        bool unedited = changes.Length == 0 && _changes.Count == 0 && commitInput is null;
        bool materialOnly = transfer is not null && changes.Length == 1 && _changes.Count == 0;
        var rest = unedited && ReferenceEquals(_restPlan?.Backend, backend) ? _restPlan : null;
        var active = _activePlan is { } plan && ReferenceEquals(plan.Backend, backend) &&
            (unedited || materialOnly || plan.Backend.ReportsInputs && batch.Changes.Length == _changes.Count)
            ? plan : null;
        InvalidateSettledField();
        _isTicking = true;
        _hasStarted = true;
        FireSimStepInputOutcome outcome = FireSimStepInputOutcome.NotApplied;
        try
        {
            var upload = transfer is null
                ? cold?.PrepareWetnessUpload()
                : transfer.Prepare(_material, changes.Length, cold);
            LastIgnoredChangeCount = batch.IgnoredCount;
            LastUploadedChangeCount = changes.Length;
            uint dispatchTick = CurrentTick + 1;
            if (rest is null && upload is null) backend.ResetDeltaCounter(dispatchTick);
            if (changes.Length > 0)
            {
                outcome = FireSimStepInputOutcome.Indeterminate;
                if (upload is null) backend.ApplyExternalChanges(dispatchTick, changes);
                else upload();
            }

            // The one-step input never enters this queue, even if apply throws.
            // Once external changes reached the GPU, later failures must not replay queued inputs.
            _changes.Consume(batch);
            CurrentTick = dispatchTick;
            outcome = FireSimStepInputOutcome.Indeterminate;
            CellDelta[] deltas;
            if (cold is not null)
            {
                // A successful direct upload wrote these exact words. Initial
                // material alone has no wetness deltas.
                deltas = upload is null ? backend.ReadDeltas(dispatchTick) : cold.Expected;
                cold.AcceptWetness(deltas);
                // A material edit publishes only after checking the handoff receipt.
                if (commitInput is null) CompleteColdEdit(cold, Array.Empty<FireSimMaterialCellReceipt>());
            }
            else if (rest is null)
            {
                backend.Simulate(dispatchTick);
                deltas = active is null ? backend.ReadDeltas(dispatchTick) :
                    active.ReadChanges(dispatchTick, transfer?.Receipt);
                backend.SwapBuffers(dispatchTick);
                if (active is not null && _changes.Count == 0)
                    _activeResult = active with { Snapshot = active.Snapshot with { Tick = dispatchTick } };
            }
            else
            {
                deltas = Array.Empty<CellDelta>();
                _restResult = rest with { Snapshot = rest.Snapshot with { Tick = dispatchTick } };
                rest.Backend.CompleteRest(dispatchTick);
            }
            commitInput?.Invoke();
            air?.Commit();
            outcome = FireSimStepInputOutcome.Committed;
            foreach (IFireSimListener listener in _listeners.ToArray())
            {
                listener.OnFireSimDeltas(deltas);
            }

            return new GpuFireStepResult(deltas, dispatchTick);
        }
        catch (Exception exception)
        {
            _restResult = null;
            _activeResult = null;
            if (outcome == FireSimStepInputOutcome.Indeterminate) _stateUncertain = true;
            throw new FireSimStepInputException(outcome, exception);
        }
        finally
        {
            _isTicking = false;
        }
    }

    public IDisposable Subscribe(IFireSimListener listener)
    {
        if (listener is null)
        {
            throw new ArgumentNullException(nameof(listener));
        }

        _listeners.Add(listener);
        return new Subscription(_listeners, listener);
    }

    private sealed class Subscription : IDisposable
    {
        private readonly List<IFireSimListener> _listeners;
        private readonly IFireSimListener _listener;
        private bool _disposed;

        public Subscription(List<IFireSimListener> listeners, IFireSimListener listener)
        {
            _listeners = listeners;
            _listener = listener;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _listeners.Remove(_listener);
            _disposed = true;
        }
    }
}
