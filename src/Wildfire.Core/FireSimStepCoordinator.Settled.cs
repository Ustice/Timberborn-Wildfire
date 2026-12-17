using System.Runtime.InteropServices;

namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // Opt-in for a backend whose only field writer is this coordinator. Keep one
    // private workspace per session. A plan consumes the read even if it fails.
    private readonly FireSimSnapshotWorkspace _settledWorkspace = new();
    private IFireSimSnapshotBackend? _settledBackend;
    private FireSimSnapshot? _settled;
    private SettledMaterialRead? _materialRead;
    /// <summary>Opaque identity shared only by consecutive plans separated by a
    /// completed rest. No references to the reusable grid arrays escape.</summary>
    public sealed class StationarySequence
    {
        internal StationarySequence() { }
    }

    public StationarySequence? PlanningSequence { get; private set; }

    private sealed record RestingField(IFireSimRestBackend Backend, FireSimSnapshot Snapshot, StationarySequence Sequence);
    private sealed record ActiveField(IFireSimFieldDeltaBackend Backend, FireSimSnapshot Snapshot)
    {
        internal CellDelta[] ReadChanges(uint tick, FireSimMaterialHandoffReceipt? receipt)
        {
            var patch = new FireSimFieldPatch(Snapshot, receipt);
            // The previous shader only supports isolated transfers. They
            // always precede its first simulation record.
            if (!Backend.ReportsInputs && receipt is not null) patch.Transfer(receipt.Token);
            var deltas = Backend.ReadDeltas(tick, ref patch);
            patch.RequireComplete();
            return deltas;
        }
    }

    private ActiveField? _activePlan;
    private ActiveField? _activeResult;
    private RestingField? _restPlan;
    private RestingField? _restResult;
    private StationarySequence? _stationary;
    private readonly ObservationPlane<ushort> _observedCells = new();
    private readonly ObservationPlane<uint> _observedTransport = new();

    /// <summary>Invalidate before any out-of-band change to buffers or parameters.</summary>
    public void InvalidateSettledField()
    {
        ThrowIfSnapshotInProgress();
        _materialRead = null;
        _restPlan = _restResult = null;
        _activePlan = _activeResult = null;
        _stationary = null;
        _settled = null;
        _settledBackend = null;
    }

    /// <summary>Read and validate the entire field once after the step, before publishing closure.</summary>
    public HashSet<uint> StageSettledField(IFireSimSnapshotBackend backend, int minimumHeat)
    {
        ValidateBackend(backend);
        var carried = _restResult;
        var updated = _activeResult;
        InvalidateSettledField();
        FireSimSnapshot snapshot;
        if (carried is not null && ReferenceEquals(backend, carried.Backend) && carried.Snapshot.Tick == CurrentTick)
        {
            snapshot = carried.Snapshot;
            _stationary = carried.Sequence;
        }
        else
        {
            snapshot = updated is not null && ReferenceEquals(backend, updated.Backend) && updated.Snapshot.Tick == CurrentTick
                ? CompleteReplay(updated.Snapshot)
                : CaptureForPlanning(backend, _settledWorkspace);
            if (backend is IFireSimRestBackend && FireSimRest.IsStationary(snapshot))
                _stationary = new StationarySequence();
        }
        var hot = _stationary is not null && minimumHeat > 0 ? new HashSet<uint>() :
            _material.HotTargets(snapshot.Cells, minimumHeat);
        _settledBackend = backend;
        _settled = snapshot;
        return hot;
    }

    private FireSimSnapshot CompleteReplay(FireSimSnapshot field)
    {
        // The old plan's commands have been consumed. Only orders queued
        // since the swap belong in this publication. Use the same validation
        // as a fresh read before a planner can observe them.
        var pending = _changes.CapturePending();
        FireSimSnapshotValidation.ValidatePending(pending);
        return field with { MaterialAuthority = _material.BorrowAuthority(), PendingChanges = pending };
    }

    /// <summary>Synchronous read only, valid until the next simulator operation.</summary>
    public ReadOnlySpan<uint> SettledTransport(IFireSimSnapshotBackend backend, uint tick) =>
        SettledTransport(backend, tick, out _);

    /// <summary>Equal non-null identities prove unchanged transport between reads.
    /// The span itself expires at the next simulator operation.</summary>
    public ReadOnlySpan<uint> SettledTransport(IFireSimSnapshotBackend backend, uint tick,
        out StationarySequence? sequence)
    {
        bool current = TryBorrowSettledField(backend, tick, out _, out var transport);
        sequence = current ? _stationary : null;
        return transport;
    }

    /// <summary>Borrow both planes from the same completed step without a readback.
    /// Consume synchronously before any subsequent simulator operation.</summary>
    public bool TryBorrowSettledField(IFireSimSnapshotBackend backend, uint tick,
        out ReadOnlySpan<ushort> cells, out ReadOnlySpan<uint> transport)
    {
        var current = Ready(backend) && _settled!.Tick == tick ? _settled : null;
        cells = current?.Cells;
        transport = current?.TransportFields;
        return current is not null;
    }

    /// <summary>Borrow read-only material planes for one synchronous slice. Never starts a readback.
    /// Keep only the identity between slices. A new capture at the same tick is a different read.</summary>
    public SettledMaterialRead? PeekSettledMaterial(IFireSimSnapshotBackend backend,
        out ReadOnlySpan<ushort> cells, out ReadOnlySpan<uint> companion, out ReadOnlySpan<uint> targets) =>
        PeekSettledMaterial(backend, out cells, out companion, out targets, out _);

    public SettledMaterialRead? PeekSettledMaterial(IFireSimSnapshotBackend backend,
        out ReadOnlySpan<ushort> cells, out ReadOnlySpan<uint> companion, out ReadOnlySpan<uint> targets,
        out ReadOnlySpan<uint> slots)
    {
        var current = Ready(backend) ? _settled : null;
        cells = current?.Cells;
        companion = current?.CompanionFields;
        targets = current?.TargetIds;
        slots = current?.SlotIds;
        return current is null ? null : _materialRead ??= new(current, _stationary);
    }

    public sealed class SettledMaterialRead
    {
        private readonly WeakReference<FireSimSnapshot> _source;
        private readonly StationarySequence? _sequence;

        internal SettledMaterialRead(FireSimSnapshot source, StationarySequence? sequence)
        {
            _source = new(source);
            _sequence = sequence;
        }

        /// <summary>Only an uninterrupted rest preserves all four material planes
        /// across publications. This does not establish the identity of a plan.</summary>
        public bool SharesPlanesWith(SettledMaterialRead? previous) =>
            ReferenceEquals(this, previous) ||
            _sequence is not null && ReferenceEquals(_sequence, previous?._sequence);

        public bool Matches(FireSimSnapshot snapshot) =>
            _source.TryGetTarget(out var previous) && ReferenceEquals(previous, snapshot);
    }

    /// <summary>Observers may outlive a dispatch. Give them independent planes.</summary>
    public bool TryObserveSettledField(IFireSimSnapshotBackend backend,
        out IReadOnlyList<ushort> cells, out IReadOnlyList<uint> transport)
    {
        if (!Ready(backend))
        {
            cells = Array.Empty<ushort>();
            transport = Array.Empty<uint>();
            return false;
        }
        cells = _observedCells.Observe(_settled!.Cells, _stationary);
        transport = _observedTransport.Observe(_settled.TransportFields, _stationary);
        return true;
    }

    // A quiet colony often has the same smoke and ash even when a plant's fuel
    // changes. Only replace a published plane when one of its bits changes.
    private sealed class ObservationPlane<T> where T : unmanaged
    {
        private T[] _last = Array.Empty<T>();
        private IReadOnlyList<T> _view = Array.Empty<T>();

        private StationarySequence? _publishedSequence;

        public IReadOnlyList<T> Observe(T[] source, StationarySequence? sequence)
        {
            // Only a completed rest can carry the same sequence across ticks.
            // Even a cold water edit starts a new one. Active fields have no key.
            if (sequence is not null && ReferenceEquals(sequence, _publishedSequence)) return _view;
            if (!MemoryMarshal.AsBytes(source.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(_last.AsSpan())))
            {
                _last = (T[])source.Clone();
                _view = new PublishedPlane<T>(_last, sequence is not null);
            }
            _publishedSequence = sequence;
            return _view;
        }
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
        var stationary = snapshot is null ? null : _stationary;
        InvalidateSettledField();
        snapshot ??= CaptureForPlanning(backend, _settledWorkspace);
        _snapshotPhase = SnapshotPhase.Planning;
        try
        {
            PlanningSequence = stationary;
            var result = plan(snapshot);
            if (stationary is not null && backend is IFireSimRestBackend resting)
                _restPlan = new(resting, snapshot, stationary);
            if (backend is IFireSimFieldDeltaBackend { ReportsTransport: true } active &&
                (active.ReportsInputs || stationary is null && snapshot.PendingChanges.Length == 0))
                _activePlan = new(active, snapshot);
            return result;
        }
        finally
        {
            PlanningSequence = null;
            _snapshotPhase = SnapshotPhase.Idle;
        }
    }
}
