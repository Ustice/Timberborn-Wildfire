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

/// <summary>Host-side authority and exact archived bytes; this class does not evolve material/fire.</summary>
internal sealed class FireSimMaterialHandoffSession
{
    private readonly int _cellCount;
    private Dictionary<int, FireSimMaterialIdentity> _active;
    private HashSet<FireSimMaterialIdentity> _known;
    private Dictionary<FireSimMaterialIdentity, FireSimMaterialArchive> _archives = new();
    private uint _lastAttemptToken;

    public FireSimMaterialHandoffSession(int cellCount, IReadOnlyList<FireSimMaterialIdentity>? initial)
    {
        _cellCount = cellCount;
        if (initial is not null && initial.Count != cellCount) throw new ArgumentException("Initial material identities must match the grid.");
        _active = (initial ?? Enumerable.Repeat(default(FireSimMaterialIdentity), cellCount).ToArray())
            .Select((identity, cell) => (identity, cell)).Where(static pair => pair.identity.IsOwned)
            .ToDictionary(static pair => pair.cell, static pair => pair.identity);
        _known = new(_active.Values);
        if (_known.Count != _active.Count) throw new ArgumentException("Initial material slots must be unique.");
    }

    internal FireSimMaterialHandoffSession(FireSimSnapshot snapshot)
        : this(snapshot.Cells.Length, snapshot.TargetIds.Select((target, cell) =>
            new FireSimMaterialIdentity(target, snapshot.SlotIds[cell])).ToArray())
    {
        _known = new(snapshot.MaterialAuthority.KnownSlots);
        _lastAttemptToken = snapshot.MaterialAuthority.LastAttemptToken;
        _archives = snapshot.MaterialAuthority.Archives.ToDictionary(static entry => entry.Identity,
            static entry => new FireSimMaterialArchive(entry.CaptureToken, entry.SourceCellIndex,
                entry.Identity, entry.PackedCell, entry.Companion));
    }

    // Sorting is only needed after a handoff. The coordinator may borrow these arrays
    // for inspection, but clones them before returning any mutable snapshot.
    private FireSimMaterialAuthoritySnapshot? _orderedAuthority;
    internal FireSimMaterialAuthoritySnapshot BorrowAuthority() => _orderedAuthority ??= new(_lastAttemptToken,
        _known.OrderBy(static id => id.TargetId).ThenBy(static id => id.SlotId).ToArray(),
        _archives.Values.OrderBy(static entry => entry.Identity.TargetId).ThenBy(static entry => entry.Identity.SlotId)
            .Select(static entry => new FireSimMaterialArchiveSnapshot(entry.Identity, entry.CaptureToken,
                entry.SourceCellIndex, entry.PackedCell, entry.Companion)).ToArray());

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
        // Alias checks need a projected map only when a slot actually moves,
        // appears or disappears. The expectations above still cover every cell.
        if (batch.ChangesOwnership) ProjectActive(batch);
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
        // Accepted receipts have already verified both ownership fields.
        if (!batch.ChangesOwnership) return;
        Dictionary<int, FireSimMaterialIdentity> active = ProjectActive(batch);
        HashSet<FireSimMaterialIdentity> known = new(_known);
        Dictionary<FireSimMaterialIdentity, FireSimMaterialArchive> archives = new(_archives);
        foreach (FireSimMaterialHandoffRequest request in batch.Requests)
        {
            if (request.Incoming.IsOwned) known.Add(request.Incoming);
            if (request.Archive is not null) archives.Remove(request.Archive.Identity);
        }
        HashSet<FireSimMaterialIdentity> activeSlots = new(active.Values);
        for (int index = 0; index < receipt.Cells.Count; index++)
        {
            FireSimMaterialIdentity prior = receipt.Cells[index].Prior;
            if (prior.IsOwned && !activeSlots.Contains(prior)) archives.Add(prior, receipt.ArchiveOutgoing(index));
        }
        _active = active;
        _known = known;
        _archives = archives;
        _orderedAuthority = null;
    }

    private Dictionary<int, FireSimMaterialIdentity> ProjectActive(FireSimMaterialHandoffBatch batch)
    {
        Dictionary<int, FireSimMaterialIdentity> active = new(_active);
        foreach (FireSimMaterialHandoffRequest request in batch.Requests) active.Remove(request.CellIndex);
        foreach (FireSimMaterialHandoffRequest request in batch.Requests)
            if (request.Incoming.IsOwned) active.Add(request.CellIndex, request.Incoming);
        if (active.Values.Distinct().Count() != active.Count)
            throw new ArgumentException("Incoming material slot is still active at another cell.");
        return active;
    }
}
