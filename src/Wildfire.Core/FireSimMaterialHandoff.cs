using System.Collections;
using System.Collections.ObjectModel;

namespace Wildfire.Core;

public readonly record struct FireSimMaterialDefinition
{
    public FireSimMaterialDefinition(WildfireMaterialClass materialClass, byte capacity,
        WildfireAshQuality ashQuality, WildfireContaminationBehavior contaminationBehavior,
        byte fuel, byte flammability, byte terrain)
    {
        if (!Enum.IsDefined(typeof(WildfireMaterialClass), materialClass) ||
            !Enum.IsDefined(typeof(WildfireAshQuality), ashQuality) ||
            !Enum.IsDefined(typeof(WildfireContaminationBehavior), contaminationBehavior))
            throw new ArgumentException("Unknown material profile enum.");
        if (capacity > 15 || fuel > 15 || flammability > 3 || terrain > 1)
            throw new ArgumentOutOfRangeException(nameof(fuel), "Material profile exceeds packed ranges.");
        PackedMaterial = (uint)fuel | ((uint)flammability << 8) | ((uint)terrain << 12);
        CompanionMaterial = new WildfireMaterialFieldState(materialClass, capacity, 0, 0,
            ashQuality, contaminationBehavior).Pack();
    }

    public uint PackedMaterial { get; }
    public uint CompanionMaterial { get; }
}

/// <summary>Session material identity: an entity target plus one stable local-footprint slot.</summary>
public readonly record struct FireSimMaterialIdentity
{
    public FireSimMaterialIdentity(uint targetId, uint slotId)
    {
        if ((targetId == 0) != (slotId == 0)) throw new ArgumentException("Unowned target and slot IDs must both be zero.");
        TargetId = targetId;
        SlotId = slotId;
    }
    public uint TargetId { get; }
    public uint SlotId { get; }
    public bool IsOwned => TargetId != 0;
}

public enum FireSimMaterialHandoffMode : uint
{
    Refresh = 0,
    Fresh = 1,
    Archived = 2,
    CapturedSource = 3,
    Baseline = 4,
    Rebuild = 5,
}

/// <summary>One immutable GPU-authored outgoing state. Only validated accepted receipts create archives.</summary>
public sealed class FireSimMaterialArchive
{
    // The archive object proves provenance. Only its immutable data is shared
    // with snapshots, so loading or copying a row cannot authorize a handoff.
    internal FireSimMaterialArchive(uint token, int cellIndex, FireSimMaterialIdentity identity, uint cell, uint companion) =>
        Snapshot = new(identity, token, cellIndex, cell, companion);

    internal FireSimMaterialArchiveSnapshot Snapshot { get; }
    public uint CaptureToken => Snapshot.CaptureToken;
    public int SourceCellIndex => Snapshot.SourceCellIndex;
    public FireSimMaterialIdentity Identity => Snapshot.Identity;
    public uint PackedCell => Snapshot.PackedCell;
    public uint Companion => Snapshot.Companion;
}

public sealed class FireSimMaterialHandoffRequest
{
    private FireSimMaterialHandoffRequest(int cellIndex, FireSimMaterialIdentity expected, FireSimMaterialIdentity incoming,
        FireSimMaterialHandoffMode mode, uint material = 0, uint companion = 0,
        int sourceCellIndex = -1, FireSimMaterialArchive? archive = null)
    {
        if (cellIndex < 0) throw new ArgumentOutOfRangeException(nameof(cellIndex));
        CellIndex = cellIndex;
        Expected = expected;
        Incoming = incoming;
        Mode = mode;
        PackedMaterial = material;
        CompanionMaterial = companion;
        SourceCellIndex = sourceCellIndex;
        Archive = archive;
    }

    public int CellIndex { get; }
    public FireSimMaterialIdentity Expected { get; }
    public FireSimMaterialIdentity Incoming { get; }
    public FireSimMaterialHandoffMode Mode { get; }
    public uint PackedMaterial { get; }
    public uint CompanionMaterial { get; }
    public int SourceCellIndex { get; }
    public FireSimMaterialArchive? Archive { get; }

    public static FireSimMaterialHandoffRequest Fresh(int cell, FireSimMaterialIdentity expectedOwner, FireSimMaterialIdentity newOwner, FireSimMaterialDefinition material)
    {
        RequireOwner(newOwner);
        if (expectedOwner == newOwner) throw new ArgumentException("A fresh owner must differ from the current owner.");
        return new(cell, expectedOwner, newOwner, FireSimMaterialHandoffMode.Fresh, material.PackedMaterial, material.CompanionMaterial);
    }

    public static FireSimMaterialHandoffRequest Refresh(int cell, FireSimMaterialIdentity owner, FireSimMaterialDefinition material)
    {
        RequireOwner(owner);
        if ((material.PackedMaterial & 15u) != 0) throw new ArgumentException("Refresh cannot supply fuel.");
        return new(cell, owner, owner, FireSimMaterialHandoffMode.Refresh, material.PackedMaterial, material.CompanionMaterial);
    }

    /// <summary>Replace a building's spent material in place. The host must hold payment until
    /// acknowledgement. Only a complete, exposed building may use this transition.</summary>
    public static FireSimMaterialHandoffRequest Rebuild(int cell, FireSimMaterialIdentity owner, FireSimMaterialDefinition material)
    {
        RequireOwner(owner);
        var profile = WildfireMaterialFieldState.Unpack(material.CompanionMaterial);
        int fuel = PackedCell.Fuel((ushort)material.PackedMaterial);
        if (profile.MaterialClass != WildfireMaterialClass.Building || fuel == 0 || fuel > profile.BurnCapacity)
            throw new ArgumentException("Rebuilding requires the original combustible building profile.", nameof(material));
        return new(cell, owner, owner, FireSimMaterialHandoffMode.Rebuild, material.PackedMaterial, material.CompanionMaterial);
    }

    public static FireSimMaterialHandoffRequest RestoreArchived(int cell, FireSimMaterialIdentity expectedOwner, FireSimMaterialArchive archive)
    {
        if (archive is null) throw new ArgumentNullException(nameof(archive));
        if (expectedOwner == archive.Identity) throw new ArgumentException("An active slot cannot also be restored from its inactive archive.");
        return new(cell, expectedOwner, archive.Identity, FireSimMaterialHandoffMode.Archived,
            archive.PackedCell & FireSimMaterialHandoffProtocol.PackedMaterialMask,
            archive.Companion & FireSimMaterialHandoffProtocol.CompanionMaterialMask, archive: archive);
    }

    public static FireSimMaterialHandoffRequest RestoreCaptured(int cell, FireSimMaterialIdentity expectedOwner, FireSimMaterialIdentity incomingOwner, int sourceCell)
    {
        RequireOwner(incomingOwner);
        if (sourceCell < 0 || sourceCell == cell) throw new ArgumentOutOfRangeException(nameof(sourceCell));
        return new(cell, expectedOwner, incomingOwner, FireSimMaterialHandoffMode.CapturedSource, sourceCellIndex: sourceCell);
    }

    public static FireSimMaterialHandoffRequest Remove(int cell, FireSimMaterialIdentity expectedOwner, bool terrain)
    {
        RequireOwner(expectedOwner);
        return SetBaseline(cell, expectedOwner, terrain ? FireSimBaselineDefinition.SolidTerrain : FireSimBaselineDefinition.Empty);
    }

    /// <summary>Reveal or update unowned material, preserving the destination's current ambient fields.</summary>
    public static FireSimMaterialHandoffRequest SetBaseline(int cell, FireSimMaterialIdentity expectedOwner, FireSimBaselineDefinition baseline)
    {
        if (!FireSimBaselineDefinition.IsCanonical(baseline.PackedMaterial, baseline.CompanionMaterial))
            throw new ArgumentException("Invalid unowned baseline definition.", nameof(baseline));
        return new(cell, expectedOwner, default, FireSimMaterialHandoffMode.Baseline,
            baseline.PackedMaterial, baseline.CompanionMaterial);
    }

    private static void RequireOwner(FireSimMaterialIdentity owner)
    {
        if (!owner.IsOwned) throw new ArgumentOutOfRangeException(nameof(owner), "Material owner must be nonzero.");
    }
}

// The batch and receipt each transfer a private array. Keep the writable
// storage out of ICollection.SyncRoot, including during a direct upload.
internal sealed class HandoffRows<T> : ReadOnlyCollection<T>, ICollection
{
    internal HandoffRows(T[] rows) : base(rows) { }
    object ICollection.SyncRoot => this;
}

/// <summary>
/// Whole transition, sorted by destination cell. Previously activated target/slot pairs require retained
/// state; a never-activated local slot may initialize from its current host-validated definition.
/// </summary>
public sealed class FireSimMaterialHandoffBatch
{
    private readonly Dictionary<int, int>? _rowByCell;

    public FireSimMaterialHandoffBatch(uint token, IEnumerable<FireSimMaterialHandoffRequest> requests)
    {
        if (token == 0) throw new ArgumentOutOfRangeException(nameof(token));
        if (requests is null) throw new ArgumentNullException(nameof(requests));
        FireSimMaterialHandoffRequest[] sorted = requests.OrderBy(static request => request.CellIndex).ToArray();
        if (sorted.Length == 0) throw new ArgumentException("Material handoff cannot be empty.", nameof(requests));
        HashSet<FireSimMaterialIdentity> outgoingSlots = new();
        HashSet<FireSimMaterialIdentity> incomingSlots = new();
        HashSet<(uint Token, int Cell)> consumedArchives = new();
        bool rebuild = sorted[0].Mode == FireSimMaterialHandoffMode.Rebuild;
        for (int index = 0; index < sorted.Length; index++)
        {
            var request = sorted[index];
            if (index > 0 && request.CellIndex == sorted[index - 1].CellIndex)
                throw new ArgumentException("A material cell cannot have two requests.", nameof(requests));
            if ((request.Mode == FireSimMaterialHandoffMode.Rebuild) != rebuild ||
                (rebuild && request.Expected.TargetId != sorted[0].Expected.TargetId))
                throw new ArgumentException("Rebuild exactly one building per batch.");
            if (request.Expected != request.Incoming) ChangesOwnership = true;
            if (request.Expected.IsOwned && !outgoingSlots.Add(request.Expected))
                throw new ArgumentException("An active material slot cannot occupy two source cells.");
            if (request.Incoming.IsOwned && !incomingSlots.Add(request.Incoming))
                throw new ArgumentException("A material slot cannot activate two destination cells.");
            if (request.Mode == FireSimMaterialHandoffMode.CapturedSource)
            {
                // A source can only supply its own identity. The unique incoming
                // slot check above therefore also rules out consuming it twice.
                _rowByCell ??= IndexRows(sorted);
                if (!_rowByCell.TryGetValue(request.SourceCellIndex, out int source) ||
                    sorted[source].Expected != request.Incoming || sorted[source].Mode == FireSimMaterialHandoffMode.Refresh)
                    throw new ArgumentException("Captured source must be present, relinquished and match its owner.");
            }
            if (request.Archive is { } archive && !consumedArchives.Add((archive.CaptureToken, archive.SourceCellIndex)))
                throw new ArgumentException("An archived material state cannot activate two destination cells.");
        }
        Token = token;
        Requests = new HandoffRows<FireSimMaterialHandoffRequest>(sorted);
    }

    public uint Token { get; }
    public IReadOnlyList<FireSimMaterialHandoffRequest> Requests { get; }
    internal bool ChangesOwnership { get; }

    // Only a move refers to a second row. The upload and receipt use the
    // same sorted row numbers that were checked when admitting the batch.
    internal int SourceRow(FireSimMaterialHandoffRequest move) => _rowByCell![move.SourceCellIndex];

    private static Dictionary<int, int> IndexRows(FireSimMaterialHandoffRequest[] sorted)
    {
        var rows = new Dictionary<int, int>(sorted.Length);
        for (int i = 0; i < sorted.Length; i++) rows.Add(sorted[i].CellIndex, i);
        return rows;
    }

    /// <returns>False only when the complete transition does not fit; nothing may be partially admitted.</returns>
    public bool ValidateAdmission(int cellCount, int capacity, IReadOnlyCollection<FireSimMaterialIdentity> knownSlots,
        IReadOnlyCollection<FireSimMaterialArchive> availableArchives)
    {
        if (cellCount <= 0 || capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        if (knownSlots is null) throw new ArgumentNullException(nameof(knownSlots));
        if (availableArchives is null) throw new ArgumentNullException(nameof(availableArchives));
        return ValidateSession(cellCount, capacity, new(knownSlots), availableArchives);
    }

    // The coordinator owns these collections for the entire synchronous check.
    internal bool ValidateSession(int cellCount, int capacity, HashSet<FireSimMaterialIdentity> known,
        IReadOnlyCollection<FireSimMaterialArchive> availableArchives)
    {
        if (cellCount <= 0 || capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        // Every slot must also match its active location in the coordinator.
        // A hidden slot in an archive must never bring back damage after repair.
        if (Requests[0].Mode == FireSimMaterialHandoffMode.Rebuild)
        {
            uint target = Requests[0].Expected.TargetId;
            int total = 0;
            foreach (var slot in known)
                if (slot.TargetId == target) total++;
            if (total != Requests.Count || availableArchives.Any(a => a.Identity.TargetId == target))
                throw new ArgumentException("Rebuilding requires every slot of the same exposed building.");
        }
        foreach (FireSimMaterialHandoffRequest request in Requests)
        {
            if (request.CellIndex >= cellCount) throw new ArgumentOutOfRangeException(nameof(cellCount), "Handoff cell is outside the grid.");
            if (request.Expected.IsOwned && !known.Contains(request.Expected))
                throw new ArgumentException("Expected owner is not known to this simulator session.");
            if (request.Mode == FireSimMaterialHandoffMode.Fresh && known.Contains(request.Incoming))
                throw new ArgumentException("Previously activated slots require retained state, not fresh fuel.");
            if (request.Mode is FireSimMaterialHandoffMode.Archived or FireSimMaterialHandoffMode.CapturedSource && !known.Contains(request.Incoming))
                throw new ArgumentException("Retained owner is not known to this simulator session.");
            if (request.Archive is { } archive && !availableArchives.Contains(archive))
                throw new ArgumentException("Retained archive is absent or already consumed at the host boundary.");
        }
        return Requests.Count <= capacity;
    }
}
