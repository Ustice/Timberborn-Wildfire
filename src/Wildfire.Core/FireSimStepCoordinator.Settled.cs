namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // Opt-in for a backend whose only field writer is this coordinator. Keep one
    // private workspace per session. A plan consumes the read even if it fails.
    private readonly FireSimSnapshotWorkspace _settledWorkspace = new();
    private IFireSimSnapshotBackend? _settledBackend;
    private FireSimSnapshot? _settled;

    /// <summary>Invalidate before any out-of-band change to buffers or parameters.</summary>
    public void InvalidateSettledField()
    {
        ThrowIfSnapshotInProgress();
        _settled = null;
        _settledBackend = null;
    }

    /// <summary>Read and validate the entire field once after the step, before publishing closure.</summary>
    public HashSet<uint> StageSettledField(IFireSimSnapshotBackend backend, int minimumHeat)
    {
        InvalidateSettledField();
        var snapshot = CaptureForPlanning(backend, _settledWorkspace);
        var hot = FireSimSnapshotInspection.HotTargets(snapshot, minimumHeat);
        _settledBackend = backend;
        _settled = snapshot;
        return hot;
    }

    /// <summary>Synchronous read only, valid until the next simulator operation.</summary>
    public ReadOnlySpan<uint> SettledTransport(IFireSimSnapshotBackend backend, uint tick) =>
        Ready(backend) && _settled!.Tick == tick ? _settled.TransportFields : default;

    /// <summary>Observers may outlive a dispatch. Give them independent planes.</summary>
    public bool TryCopySettledObservation(IFireSimSnapshotBackend backend, out ushort[] cells, out uint[] transport)
    {
        if (!Ready(backend))
        {
            cells = Array.Empty<ushort>();
            transport = Array.Empty<uint>();
            return false;
        }
        cells = (ushort[])_settled!.Cells.Clone();
        transport = (uint[])_settled.TransportFields.Clone();
        return true;
    }

    private bool Ready(IFireSimSnapshotBackend backend) =>
        _settled is not null && ReferenceEquals(backend, _settledBackend) && CurrentTick == _settled.Tick &&
        !_isTicking && !_stateUncertain && _completeMaterialHistory && _snapshotPhase == SnapshotPhase.Idle;

    /// <summary>
    /// The backend must invalidate before any independent write. The planner must
    /// neither retain nor change the reusable workspace, including after returning.
    /// Saves and external inspection always read fresh buffers.
    /// </summary>
    public T PlanSettledField<T>(IFireSimSnapshotBackend backend, Func<FireSimSnapshot, T> plan)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        ValidateBackend(backend);
        var snapshot = Ready(backend) ? _settled : null;
        InvalidateSettledField();
        if (snapshot is null)
            return WithPlanningSnapshot(backend, _settledWorkspace, plan);
        _snapshotPhase = SnapshotPhase.Planning;
        try { return plan(snapshot); }
        finally { _snapshotPhase = SnapshotPhase.Idle; }
    }
}
