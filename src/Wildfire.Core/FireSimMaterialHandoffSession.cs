namespace Wildfire.Core;

public interface IFireSimMaterialHandoffSimulator : IFireSimStepInputSimulator
{
    GpuFireStepResult? TryHandoffMaterial(FireSimMaterialHandoffBatch batch, Action<FireSimMaterialHandoffReceipt> commit);
    /// <summary>Exact pair membership, including active and archived slots. Unavailable authority throws.</summary>
    bool IsSlotKnown(FireSimMaterialIdentity identity);
    bool TryGetMaterialArchive(FireSimMaterialIdentity identity, out FireSimMaterialArchive archive);
}

public interface IFireSimMaterialHandoffBackend : IFireSimStepBackend
{
    int MaterialHandoffCapacity { get; }
    // Reserve scratch command/delta storage before uploading control data; no active field dispatch.
    void PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int orderedCommandCount);
    uint[] ReadMaterialHandoffHeader();
    uint[] ReadMaterialHandoffReceipts(int count);
}

/// <summary>The header and cell receipts share one buffer. Read exactly
/// one padded header row followed by one row per requested cell.</summary>
public interface IFireSimPackedMaterialHandoffBackend : IFireSimMaterialHandoffBackend
{
    uint[] ReadMaterialHandoffRows(int requestCount);
}

/// <summary>Host-side authority and exact archived bytes; this class does not evolve material/fire.</summary>
internal sealed class FireSimMaterialHandoffSession
{
    private readonly int _cellCount;
    private readonly Dictionary<int, FireSimMaterialIdentity> _active = new();
    private readonly HashSet<FireSimMaterialIdentity> _known;
    private readonly Dictionary<FireSimMaterialIdentity, FireSimMaterialArchive> _archives = new();
    private uint _lastAttemptToken;

    public FireSimMaterialHandoffSession(int cellCount, IReadOnlyList<FireSimMaterialIdentity>? initial)
    {
        _cellCount = cellCount;
        if (initial is not null && initial.Count != cellCount) throw new ArgumentException("Initial material identities must match the grid.");
        if (initial is not null)
        {
            for (int cell = 0; cell < cellCount; cell++)
            {
                var identity = initial[cell];
                if (identity.IsOwned) _active.Add(cell, identity);
            }
        }
        _known = new(_active.Values);
        if (_known.Count != _active.Count) throw new ArgumentException("Initial material slots must be unique.");
    }

    // Only called with a validated snapshot. Validation already checked every
    // target/slot pair and the exact partition of active and archived slots.
    internal FireSimMaterialHandoffSession(FireSimSnapshot snapshot)
    {
        _cellCount = snapshot.Cells.Length;
        for (int cell = 0; cell < _cellCount; cell++)
        {
            uint target = snapshot.TargetIds[cell];
            if (target != 0) _active.Add(cell, new(target, snapshot.SlotIds[cell]));
        }
        _known = new(snapshot.MaterialAuthority.KnownSlots);
        _lastAttemptToken = snapshot.MaterialAuthority.LastAttemptToken;
        _archives = snapshot.MaterialAuthority.Archives.ToDictionary(static entry => entry.Identity,
            static entry => new FireSimMaterialArchive(entry.CaptureToken, entry.SourceCellIndex,
                entry.Identity, entry.PackedCell, entry.Companion));
    }

    // Sorting is only needed after a handoff. The coordinator may borrow these arrays
    // for inspection, but clones them before returning any mutable snapshot.
    private FireSimMaterialAuthoritySnapshot? _orderedAuthority;
    private FireSimMaterialIdentity[]? _orderedKnown;
    private readonly List<FireSimMaterialIdentity> _additions = new();

    // Harvest, relocation and archival never remove a known identity. Sort
    // only newly admitted slots, even across several edits between snapshots.
    // An earlier planning read may still have a reference to the old array.
    private FireSimMaterialIdentity[] OrderedKnown()
    {
        if (_orderedKnown is null)
        {
            var initial = _known.ToArray();
            Array.Sort(initial, CompareSlots);
            return _orderedKnown = initial;
        }
        if (_additions.Count == 0) return _orderedKnown;

        _additions.Sort(CompareSlots);
        var merged = new FireSimMaterialIdentity[_known.Count];
        int next = 0, old = 0;
        foreach (var slot in _additions)
        {
            while (old < _orderedKnown.Length && CompareSlots(_orderedKnown[old], slot) < 0)
                merged[next++] = _orderedKnown[old++];
            merged[next++] = slot;
        }
        Array.Copy(_orderedKnown, old, merged, next, _orderedKnown.Length - old);
        _additions.Clear();
        return _orderedKnown = merged;
    }

    private static int CompareSlots(FireSimMaterialIdentity a, FireSimMaterialIdentity b) =>
        a.TargetId == b.TargetId ? a.SlotId.CompareTo(b.SlotId) : a.TargetId.CompareTo(b.TargetId);

    private FireSimMaterialArchiveSnapshot[] OrderedArchives()
    {
        if (_archives.Count == 0) return Array.Empty<FireSimMaterialArchiveSnapshot>();
        var rows = new FireSimMaterialArchiveSnapshot[_archives.Count];
        int next = 0;
        foreach (var archive in _archives.Values) rows[next++] = archive.Snapshot;
        Array.Sort(rows, static (a, b) => CompareSlots(a.Identity, b.Identity));
        return rows;
    }

    internal FireSimMaterialAuthoritySnapshot BorrowAuthority() =>
        _orderedAuthority ??= new(_lastAttemptToken, OrderedKnown(), OrderedArchives());

    internal bool MatchesActive(uint[] targets, uint[] slots)
    {
        if (targets.Length != _cellCount || slots.Length != _cellCount) return false;
        // Each visited cell is unique. Matching every nonempty pair and the
        // cardinality also rejects an owner silently cleared by the backend.
        int matched = 0;
        for (int cell = 0; cell < targets.Length; cell++)
        {
            if ((targets[cell] | slots[cell]) == 0) continue;
            if (!_active.TryGetValue(cell, out var owner) ||
                owner.TargetId != targets[cell] || owner.SlotId != slots[cell]) return false;
            matched++;
        }
        return matched == _active.Count;
    }

    // Only after an exact ownership match or a confirmed stationary step.
    // Most cells are unowned. Visit the owners directly for closure.
    internal HashSet<uint> HotTargets(ushort[] cells, int minimumHeat)
    {
        var hot = new HashSet<uint>();
        foreach (var pair in _active)
            if (FireSimSnapshotInspection.IsHot(cells[pair.Key], minimumHeat))
                hot.Add(pair.Value.TargetId);
        return hot;
    }

    public bool OwnsCell(int index, FireSimMaterialIdentity identity) =>
        _active.TryGetValue(index, out var owner) && owner == identity;

    public bool IsSlotKnown(FireSimMaterialIdentity identity) => _known.Contains(identity);

    public bool TryGetArchive(FireSimMaterialIdentity identity, out FireSimMaterialArchive archive) => _archives.TryGetValue(identity, out archive!);

    public bool Prepare(FireSimMaterialHandoffBatch batch, int capacity)
    {
        if (batch is null) throw new ArgumentNullException(nameof(batch));
        if (batch.Token <= _lastAttemptToken) throw new ArgumentException("Material transaction token was already attempted or is stale.");
        if (!batch.ValidateSession(_cellCount, capacity, _known, _archives.Values)) return false;
        foreach (FireSimMaterialHandoffRequest request in batch.Requests)
        {
            _active.TryGetValue(request.CellIndex, out FireSimMaterialIdentity current);
            if (current != request.Expected) throw new ArgumentException("Expected material slot does not match current host ownership.");
        }
        // Incoming identities are unique within the batch. Fresh identities were
        // never known, archives are inactive, and captured moves must relinquish
        // their exact source in this batch. Refresh keeps the same owner. Thus
        // no incoming identity can alias an untouched cell.
        return true;
    }

    public void BeginAttempt(uint token)
    {
        _lastAttemptToken = token;
        // A rejected attempt or an unowned water change advances the token
        // without changing either ordered array. Public snapshots still clone.
        if (_orderedAuthority is not null)
            _orderedAuthority = _orderedAuthority with { LastAttemptToken = token };
    }

    public void Commit(FireSimMaterialHandoffBatch batch, FireSimMaterialHandoffReceipt receipt)
    {
        if (!receipt.Accepted)
        {
            // A rejected operation is safe only while GPU ownership still agrees with host authority.
            // Report actual prior identities; never adopt them silently or continue with a divergent map.
            for (int index = 0; index < receipt.Cells.Count; index++)
                if (receipt.Cells[index].Prior != batch.Requests[index].Expected)
                    throw new InvalidOperationException("Rejected material receipt exposes divergent GPU ownership; reconcile before further simulation.");
            return; // Ordinary inputs and simulation still completed under the unchanged material map.
        }
        // Both receipt paths verified every prior and applied identity before we got
        // here. No listener or host callback runs until this entire edit finishes.
        if (!batch.ChangesOwnership) return;
        _orderedAuthority = null;
        foreach (var request in batch.Requests)
        {
            if (request.Expected == request.Incoming) continue;
            if (request.Incoming.IsOwned) _active[request.CellIndex] = request.Incoming;
            else _active.Remove(request.CellIndex);
            if (request.Mode == FireSimMaterialHandoffMode.Fresh)
            {
                if (!_known.Add(request.Incoming)) throw new InvalidOperationException("New slot was already known.");
                if (_orderedKnown is not null) _additions.Add(request.Incoming);
            }
            if (request.Archive is { } archive) _archives.Remove(archive.Identity);
        }
        // The receipt excludes owners moved elsewhere in the same transaction.
        foreach (var outgoing in receipt.OutgoingArchives)
            _archives.Add(outgoing.Identity, outgoing);
    }
}
