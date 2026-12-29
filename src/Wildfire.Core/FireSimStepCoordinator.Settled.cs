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
        // Wetness and material edits break the fuel proof but leave air and
        // landed ash untouched. Keep only the first identity, never a chain.
        internal StationarySequence() => TransportOrigin = this;
        private StationarySequence(StationarySequence prior, FireSimMaterialHandoffBatch? accepted)
        {
            TransportOrigin = prior.TransportOrigin;
            // Never keep a chain of prior sequences or a large list of requests alive.
            if (accepted is null) return;
            _before = new(prior);
            _accepted = new(accepted);
        }
        private StationarySequence TransportOrigin { get; }
        private readonly WeakReference<StationarySequence>? _before;
        private readonly WeakReference<FireSimMaterialHandoffBatch>? _accepted;
        internal StationarySequence AfterColdEdit(FireSimMaterialHandoffBatch? accepted) => new(this, accepted);

        internal bool Applied(StationarySequence before, FireSimMaterialHandoffBatch batch) =>
            _before is not null && _before.TryGetTarget(out var prior) && ReferenceEquals(before, prior) &&
            _accepted is not null && _accepted.TryGetTarget(out var actual) && ReferenceEquals(batch, actual);

        /// <summary>Only transport words are guaranteed to match across cold edits.</summary>
        public bool SharesTransportWith(StationarySequence? previous) =>
            ReferenceEquals(TransportOrigin, previous?.TransportOrigin);
    }

    public StationarySequence? PlanningSequence { get; private set; }

    private sealed record RestingField(IFireSimRestBackend Backend, FireSimSnapshot Snapshot,
        StationarySequence Sequence, object? BaselineIdentity);
    private sealed record ActiveField(IFireSimFieldDeltaBackend Backend, FireSimSnapshot Snapshot,
        HashSet<int>? Pages, object? BaselineIdentity)
    {
        internal ActiveField ReadChanges(uint tick, FireSimMaterialHandoffReceipt? receipt, out CellDelta[] deltas)
        {
            var patch = new FireSimFieldPatch(Snapshot, receipt, Pages);
            // The previous shader only supports isolated transfers. They
            // always precede its first simulation record.
            if (!Backend.ReportsInputs && receipt is not null) patch.Transfer(receipt.Token);
            deltas = Backend.ReadDeltas(tick, ref patch);
            patch.RequireComplete();
            return this with
            {
                Snapshot = Snapshot with { Tick = tick },
                BaselineIdentity = patch.StaticMaterialChanged ? null : BaselineIdentity
            };
        }
    }

    private ActiveField? _activePlan;
    private ActiveField? _activeResult;
    private RestingField? _restPlan;
    private RestingField? _restResult;
    private StationarySequence? _stationary;
    private readonly HashSet<int> _editedPages = new();
    private HashSet<int>? _settledPages;
    private StationarySequence? _observedSequence;
    private IReadOnlyList<ushort>? _observedCells;
    private IReadOnlyList<uint>? _observedTransport;
    private bool _observationCurrent;
    private const int PageThreshold = 65536;

    /// <summary>Invalidate before any out-of-band change to buffers or parameters.</summary>
    public void InvalidateSettledField()
    {
        ThrowIfSnapshotInProgress();
        _observationCurrent = false;
        _settledPages = null;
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
        object? baseline = null;
        FireSimSnapshot snapshot;
        if (carried is not null && ReferenceEquals(backend, carried.Backend) && carried.Snapshot.Tick == CurrentTick)
        {
            snapshot = carried.Snapshot;
            _stationary = carried.Sequence;
            baseline = carried.BaselineIdentity;
        }
        else
        {
            if (updated is not null && ReferenceEquals(backend, updated.Backend) && updated.Snapshot.Tick == CurrentTick)
            {
                snapshot = CompleteReplay(updated.Snapshot);
                _settledPages = updated.Pages;
                baseline = updated.BaselineIdentity;
            }
            else snapshot = CaptureForPlanning(backend, _settledWorkspace);
            if (backend is IFireSimRestBackend && FireSimRest.IsStationary(snapshot))
                _stationary = new StationarySequence();
        }
        var hot = _stationary is not null && minimumHeat > 0 ? new HashSet<uint>() :
            _material.HotTargets(snapshot.Cells, minimumHeat);
        _settledBackend = backend;
        _settled = snapshot;
        _materialRead = new(snapshot, _stationary, baseline);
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
        return current is null ? null : _materialRead;
    }

    public sealed class SettledMaterialRead
    {
        private readonly WeakReference<FireSimSnapshot> _source;
        private readonly StationarySequence? _sequence;

        internal object BaselineIdentity { get; }

        internal SettledMaterialRead(FireSimSnapshot source, StationarySequence? sequence, object? baseline)
        {
            _source = new(source);
            _sequence = sequence;
            BaselineIdentity = baseline ?? new object();
        }

        /// <summary>The exact batch was accepted against this prior stationary field.
        /// Only uninterrupted rests may separate that edit from this read.</summary>
        public bool AppliedWhileCold(StationarySequence before, FireSimMaterialHandoffBatch batch) =>
            _sequence?.Applied(before, batch) == true;

        /// <summary>Only an uninterrupted rest preserves all four material planes
        /// across publications. This does not establish the identity of a plan.</summary>
        public bool SharesPlanesWith(SettledMaterialRead? previous) =>
            ReferenceEquals(this, previous) ||
            _sequence is not null && ReferenceEquals(_sequence, previous?._sequence);

        /// <summary>Only the static material bits and target/slot identities match.
        /// Heat, fuel, wetness, soil and transport can change between these reads.</summary>
        public bool SharesBaselineWith(SettledMaterialRead? previous) =>
            ReferenceEquals(BaselineIdentity, previous?.BaselineIdentity);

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
        // Scorch, construction and safety may ask separately in one dispatch.
        // Invalidation ends the publication even if the tick number stays put.
        if (_observationCurrent)
        {
            cells = _observedCells!;
            transport = _observedTransport!;
            return true;
        }
        var field = _settled!;
        bool stationary = _stationary is not null;
        bool sameTransport = _stationary?.SharesTransportWith(_observedSequence) == true;
        var nextCells = sameTransport && ReferenceEquals(_stationary, _observedSequence)
            ? _observedCells!
            : Observe(field.Cells, _observedCells, stationary, sameTransport ? _editedPages : _settledPages);
        var nextTransport = sameTransport ? _observedTransport!
            : Observe(field.TransportFields, _observedTransport, stationary, _settledPages);

        _editedPages.Clear();
        _observedSequence = _stationary;
        cells = _observedCells = nextCells;
        transport = _observedTransport = nextTransport;
        _observationCurrent = true;
        return true;
    }

    private static IReadOnlyList<T> Observe<T>(T[] source, IReadOnlyList<T>? previous, bool stationary,
        HashSet<int>? editedPages) where T : unmanaged
    {
        if (previous is PublishedPages<T> pages) return pages.Update(source, stationary, editedPages);
        if (previous is PublishedPlane<T> plane &&
            MemoryMarshal.AsBytes(plane.Span).SequenceEqual(MemoryMarshal.AsBytes(source.AsSpan()))) return plane;
        return source.Length >= PageThreshold
            ? new PublishedPages<T>(source, stationary)
            : new PublishedPlane<T>((T[])source.Clone(), stationary);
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
        var baseline = snapshot is null ? null : _materialRead?.BaselineIdentity;
        // A patch covers exactly one step. After a skipped observation or a
        // fresh capture we must compare against the entire previous view.
        var pages = snapshot is not null && _observationCurrent && _cellCount >= PageThreshold
            ? _editedPages : null;
        InvalidateSettledField();
        snapshot ??= CaptureForPlanning(backend, _settledWorkspace);
        _snapshotPhase = SnapshotPhase.Planning;
        try
        {
            PlanningSequence = stationary;
            var result = plan(snapshot);
            if (stationary is not null && backend is IFireSimRestBackend resting)
                _restPlan = new(resting, snapshot, stationary, baseline);
            if (backend is IFireSimFieldDeltaBackend { ReportsTransport: true } active &&
                (active.ReportsInputs || stationary is null && snapshot.PendingChanges.Length == 0))
                _activePlan = new(active, snapshot, pages, baseline);
            return result;
        }
        finally
        {
            PlanningSequence = null;
            _snapshotPhase = SnapshotPhase.Idle;
        }
    }
}
