namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    private bool _completeMaterialHistory = true;
    public FireSimSnapshotCapability SnapshotCapability => _completeMaterialHistory
        ? FireSimSnapshotCapability.CompleteMaterialHistory : FireSimSnapshotCapability.LegacyMaterialHistoryUnavailable;
    /// <summary>Restore only into a new unpublished coordinator, never independently over live GPU state.</summary>
    public FireSimStepCoordinator(FireSimSnapshot snapshot, int changeCapacity)
        : this(snapshot, changeCapacity, out _) { }

    /// <summary>Transfer the five validated copies to the backend for initial upload.
    /// Neither the input snapshot nor the coordinator shares mutable arrays with the caller.</summary>
    public FireSimStepCoordinator(FireSimSnapshot snapshot, int changeCapacity, out FireSimSnapshotBuffers upload)
    {
        var validated = FireSimSnapshotValidation.ValidateAndClone(snapshot);
        if (changeCapacity <= 0) throw new ArgumentOutOfRangeException(nameof(changeCapacity));
        _cellCount = validated.Cells.Length;
        _changeCapacity = changeCapacity;
        _material = new(validated);
        CurrentTick = validated.Tick;
        _hasStarted = true;
        foreach (var change in validated.PendingChanges) _changes.Add(change);
        upload = new(validated.Cells, validated.TransportFields, validated.CompanionFields,
            validated.TargetIds, validated.SlotIds);
    }

    public FireSimSnapshot CaptureSnapshot(IFireSimSnapshotBackend backend) => CaptureValidatedSnapshot(backend).Take();

    public ValidatedFireSimSnapshot CaptureValidatedSnapshot(IFireSimSnapshotBackend backend)
    {
        if (!_completeMaterialHistory) throw new InvalidOperationException("Complete material history is unavailable after legacy restore.");
        return CaptureSnapshotCore(backend);
    }

    /// <summary>Validated scratch copy, valid only until the next use of this workspace.</summary>
    public FireSimSnapshot CaptureForPlanning(IFireSimSnapshotBackend backend, FireSimSnapshotWorkspace workspace)
        => WithPlanningSnapshot(backend, workspace, static snapshot => snapshot);

    /// <summary>
    /// Run synchronous planning while coordinator writes and nested reads are blocked.
    /// Only a validated workspace copy reaches the planner. Backends must separately
    /// prevent writes outside this coordinator for the duration of the call.
    /// </summary>
    public T WithPlanningSnapshot<T>(IFireSimSnapshotBackend backend, FireSimSnapshotWorkspace workspace,
        Func<FireSimSnapshot, T> plan)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if (workspace is null) throw new ArgumentNullException(nameof(workspace));
        if (!_completeMaterialHistory) throw new InvalidOperationException("Complete material history is unavailable after legacy restore.");
        return ReadSnapshot(backend, workspace, source =>
        {
            var snapshot = workspace.CopyFromMatchedBackend(source);
            _snapshotPhase = SnapshotPhase.Planning;
            return plan(snapshot);
        });
    }

    public FireSimLegacySnapshot CaptureLegacySnapshot(IFireSimSnapshotBackend backend)
    {
        var snapshot = CaptureSnapshotCore(backend).Take();
        return new(snapshot.Tick, snapshot.Cells, snapshot.TransportFields);
    }

    /// <summary>Read a fresh, validated transport word without publishing a snapshot.
    /// Like a legacy capture this also works after a buffer-only restore.</summary>
    public uint InspectTransportCell(IFireSimSnapshotBackend backend, int cellIndex)
    {
        if ((uint)cellIndex >= _cellCount) throw new ArgumentOutOfRangeException(nameof(cellIndex));
        return ReadSnapshot(backend, _settledWorkspace, snapshot =>
        {
            FireSimSnapshotValidation.ValidateBorrowed(snapshot);
            return snapshot.TransportFields[cellIndex];
        });
    }

    private ValidatedFireSimSnapshot CaptureSnapshotCore(IFireSimSnapshotBackend backend) =>
        ReadSnapshot(backend, _settledWorkspace, ValidatedFireSimSnapshot.Create);

    // No public visitor. Only these fixed queries may view backend-owned buffers.
    public void RequireUnchanged(IFireSimSnapshotBackend backend, FireSimSnapshot expected) =>
        Inspect(backend, actual =>
        {
            FireSimSnapshotInspection.RequireUnchanged(expected, actual);
            return true;
        });

    public HashSet<uint> CaptureHotTargets(IFireSimSnapshotBackend backend, int minimumHeat) =>
        Inspect(backend, snapshot => FireSimSnapshotInspection.HotTargets(snapshot, minimumHeat));

    private T Inspect<T>(IFireSimSnapshotBackend backend, Func<FireSimSnapshot, T> query)
    {
        if (!_completeMaterialHistory) throw new InvalidOperationException("Complete material history is unavailable after legacy restore.");
        // An independent comparison may be checking the last plan itself.
        // Never overwrite that evidence with the values we are checking.
        return ReadSnapshot(backend, null, snapshot =>
        {
            FireSimSnapshotValidation.ValidateBorrowed(snapshot);
            return query(snapshot);
        });
    }

    private T ReadSnapshot<T>(IFireSimSnapshotBackend backend, FireSimSnapshotWorkspace? workspace,
        Func<FireSimSnapshot, T> consume)
    {
        ValidateBackend(backend);
        // An independent inspection supersedes any earlier staged read, even
        // when the new backend observation fails validation.
        InvalidateSettledField();
        _snapshotPhase = SnapshotPhase.Reading;
        try
        {
            var grid = backend.SnapshotGrid;
            var parameters = backend.SnapshotParameters;
            var seed = backend.SnapshotSeed;
            var buffers = workspace?.Read(backend, _cellCount) ?? backend.ReadSnapshotBuffers();
            if (!_material.MatchesActive(buffers.TargetIds, buffers.SlotIds))
            {
                _stateUncertain = true;
                throw new InvalidOperationException("GPU ownership does not match coordinator authority; a complete snapshot cannot be captured.");
            }
            return consume(new(FireSimSnapshot.CurrentVersion, grid, CurrentTick,
                parameters, seed, buffers.Cells, buffers.TransportFields, buffers.CompanionFields,
                buffers.TargetIds, buffers.SlotIds, _material.BorrowAuthority(), _changes.CapturePending()));
        }
        finally { _snapshotPhase = SnapshotPhase.Idle; }
    }

    /// <summary>Legacy buffer-only restore is allowed once, before any simulation/admission; failure cannot be cleared in place.</summary>
    public void InitializeLegacyBuffers(uint tick, Action initializeBuffers)
    {
        if (initializeBuffers is null) throw new ArgumentNullException(nameof(initializeBuffers));
        ThrowIfSnapshotInProgress();
        if (_stateUncertain || _isTicking || _hasStarted || CurrentTick != 0 || PendingChangeCount != 0)
            throw new InvalidOperationException("Legacy restore is initialization-only; construct a new simulator.");
        InvalidateSettledField();
        _hasStarted = true;
        _completeMaterialHistory = false;
        _stateUncertain = true;
        _snapshotPhase = SnapshotPhase.Reading; // Blocks input/step/capture reentry through backend callbacks.
        try
        {
            initializeBuffers();
            CurrentTick = tick;
            _stateUncertain = false;
        }
        finally { _snapshotPhase = SnapshotPhase.Idle; }
    }

    /// <summary>Backends also use this guard for mutable simulator parameters during synchronous capture.</summary>
    public void ThrowIfSnapshotInProgress()
    {
        if (_snapshotPhase != SnapshotPhase.Idle) throw new InvalidOperationException("Simulator input mutation and stepping cannot reenter snapshot capture.");
    }
}
