using Wildfire.Core;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Mapping;

/// <summary>
/// Derive one whole material transition from current desired projections and one complete GPU checkpoint.
/// Caller holds the shared native guard and validates native membership/state before execution. This
/// planner neither executes a step nor certifies native eligibility, profile changes or readiness.
/// </summary>
internal sealed class TimberbornDesiredMaterialReconciliation
{
    // One planner per guarded owned session. Only value-type index storage
    // survives a call. No archive, snapshot, live object or permission does.
    private readonly HashSet<Guid> _freshEligible = new();
    private readonly HashSet<Guid> _contributingOwners = new();
    private readonly HashSet<FireSimMaterialIdentity> _known = new();
    private readonly HashSet<FireSimMaterialIdentity> _seen = new();
    private bool _planning;

    internal static FireSimMaterialHandoffBatch? Plan(TimberbornNativeMaterialRegistry registry,
        IReadOnlyDictionary<Guid, OwnedBodyRetention> canonicalOwners, IFireSimSnapshotSimulator simulator,
        IReadOnlyCollection<Guid> freshEligibleOwners) => Plan(registry, canonicalOwners, simulator, freshEligibleOwners, Array.Empty<Guid>());

    // This permission is derived from the same settled native observation as desired projections,
    // never inferred from missing projection, empty public yield, or a saved caller-supplied list.
    internal static FireSimMaterialHandoffBatch? Plan(TimberbornNativeMaterialRegistry registry,
        IReadOnlyDictionary<Guid, OwnedBodyRetention> canonicalOwners, IFireSimSnapshotSimulator simulator,
        IReadOnlyCollection<Guid> freshEligibleOwners, IReadOnlyCollection<Guid> detachedHarvestOwners) =>
        new TimberbornDesiredMaterialReconciliation().PlanCore(registry, canonicalOwners.ToDictionary(pair => pair.Key, pair => pair.Value),
            simulator, freshEligibleOwners, detachedHarvestOwners,
            () => FireSimSnapshotValidation.ValidateAndClone(simulator.CaptureSnapshot()));

    // Caller owns the guarded operation and has already copied/validated this complete
    // checkpoint and owner map. Final simulator revalidation remains mandatory before publication.
    internal FireSimMaterialHandoffBatch? PlanCaptured(TimberbornNativeMaterialRegistry registry,
        IReadOnlyDictionary<Guid, OwnedBodyRetention> canonicalOwners, IFireSimSnapshotSimulator simulator,
        FireSimSnapshot snapshot, IReadOnlyCollection<Guid> freshEligibleOwners, IReadOnlyCollection<Guid> detachedHarvestOwners)
    {
        if (_planning) throw new InvalidOperationException("Material planning cannot reenter the same session.");
        _planning = true;
        try
        {
            return PlanCore(registry, canonicalOwners, simulator, freshEligibleOwners, detachedHarvestOwners, () => snapshot);
        }
        finally
        {
            _freshEligible.Clear();
            _contributingOwners.Clear();
            _known.Clear();
            _seen.Clear();
            _planning = false;
        }
    }

    private FireSimMaterialHandoffBatch? PlanCore(TimberbornNativeMaterialRegistry registry,
        IReadOnlyDictionary<Guid, OwnedBodyRetention> canonicalOwners, IFireSimSnapshotSimulator simulator,
        IReadOnlyCollection<Guid> freshEligibleOwners, IReadOnlyCollection<Guid> detachedHarvestOwners, Func<FireSimSnapshot> capture)
    {
        if (registry is null) throw new ArgumentNullException(nameof(registry));
        if (canonicalOwners is null) throw new ArgumentNullException(nameof(canonicalOwners));
        if (simulator is null) throw new ArgumentNullException(nameof(simulator));
        if (simulator is not IFireSimMaterialHandoffSimulator handoff)
            throw new NotSupportedException("Desired material planning requires handoff capability on the same snapshot simulator.");
        if (freshEligibleOwners is null) throw new ArgumentNullException(nameof(freshEligibleOwners));
        var owners = canonicalOwners;
        _freshEligible.EnsureCapacity(freshEligibleOwners.Count);
        foreach (var id in freshEligibleOwners)
            if (id == Guid.Empty || !_freshEligible.Add(id) ||
                !owners.TryGetValue(id, out var retention) || retention != OwnedBodyRetention.RetainedBody)
                throw new ArgumentException("Fresh eligibility must be an explicit unique subset of current retained owners.");
        if (detachedHarvestOwners is null) throw new ArgumentNullException(nameof(detachedHarvestOwners));
        var detachedHarvests = detachedHarvestOwners.ToHashSet();
        if (detachedHarvests.Count != detachedHarvestOwners.Count || detachedHarvests.Any(id =>
            !owners.TryGetValue(id, out var retention) || retention != OwnedBodyRetention.RetainedBody || _freshEligible.Contains(id)))
            throw new ArgumentException("Detached harvest requires unique retained owners without first-activation permission.");
        if (simulator.SnapshotCapability != FireSimSnapshotCapability.CompleteMaterialHistory)
            throw new NotSupportedException("Desired material planning requires complete GPU history.");
        var snapshot = capture();
        if (registry.Grid != snapshot.Grid || snapshot.Grid != new FireGrid(handoff.Width, handoff.Height, handoff.Depth))
            throw new ArgumentException("Desired native and actual simulator grids must have identical dimensions.");
        var bindings = registry.CaptureBindings();
        // Registry already validated its immutable published bindings. Check the association without
        // constructing another registry and cloning/revalidating every cell a third time.
        if (snapshot.MaterialAuthority.KnownSlots.Any(identity => !registry.IsSlotBound(identity.TargetId, identity.SlotId)))
            throw new ArgumentException("Every simulator material identity requires an exact retained native Guid/local-slot binding.");
        // Registry binding IDs are unique and nonempty by construction. Checking every
        // key and the count proves the sets match without building a second set.
        if (owners.Count != bindings.Entities.Count || bindings.Entities.Any(entity =>
            !owners.TryGetValue(entity.EntityId, out var value) ||
            value is not (OwnedBodyRetention.RetainedBody or OwnedBodyRetention.RetiredNativeOwner)))
            throw new ArgumentException("Every retained native binding requires one explicit canonical owner retention.");

        // This exact snapshot came from the coordinator that excludes writes
        // throughout this call. Query it directly for the few changing slots.
        // Independent snapshots still need to agree on every bound identity.
        bool borrowed = simulator is TimberbornComputeFireSimulator compute && compute.IsPlanningSnapshot(snapshot);
        Dictionary<FireSimMaterialIdentity, FireSimMaterialArchive>? archives = null;
        if (!borrowed)
            archives = CheckAuthority();
#if WILDFIRE_VERIFY_PROJECTION
        else
            CheckAuthority();
#endif
        Dictionary<FireSimMaterialIdentity, FireSimMaterialArchive> CheckAuthority()
        {
            _known.EnsureCapacity(snapshot.MaterialAuthority.KnownSlots.Length);
            foreach (var slot in snapshot.MaterialAuthority.KnownSlots) _known.Add(slot);
            return ReadAgreedArchives(bindings, snapshot, handoff, _known);
        }
        bool IsKnown(FireSimMaterialIdentity slot) =>
            borrowed ? handoff.IsSlotKnown(slot) : _known.Contains(slot);
        bool TryArchive(FireSimMaterialIdentity slot, out FireSimMaterialArchive value) =>
            archives is null ? handoff.TryGetMaterialArchive(slot, out value) : archives.TryGetValue(slot, out value!);

        var desired = registry.DesiredCells;
        ValidateDesired(desired.Values, owners, registry, detachedHarvests);

        var scan = (simulator as TimberbornComputeFireSimulator)?.BaselineScan;
        var changes = ChangedCells(snapshot, registry, scan);
#if WILDFIRE_VERIFY_PROJECTION
        if (scan is not null && !changes.SequenceEqual(ChangedCells(snapshot, registry, null)))
            throw new InvalidOperationException("Prepared baseline differs from the complete material scan.");
#endif
        if (changes.Count == 0) return null;

        // Only a moved, previously active slot needs the inverse cell map.
        Dictionary<FireSimMaterialIdentity, int>? active = null;
        var pending = new Queue<int>(changes);
        var requests = new Dictionary<int, FireSimMaterialHandoffRequest>();
        while (pending.TryDequeue(out int cell))
        {
            if (requests.ContainsKey(cell)) continue;
            var expected = new FireSimMaterialIdentity(snapshot.TargetIds[cell], snapshot.SlotIds[cell]);
            if (!desired.TryGetValue(cell, out var resolved) || resolved.Owner is not { } owner)
            {
                requests.Add(cell, registry.CreateBaselineRequest(cell, expected));
                continue;
            }
            var incoming = new FireSimMaterialIdentity(owner.TargetId, owner.SlotId);
            if (incoming == expected)
                throw new InvalidOperationException("A captured source cannot remain active at its previous cell.");
            if (!IsKnown(incoming))
            {
                if (!_freshEligible.Contains(owner.EntityId))
                    throw new NotSupportedException("Never-activated native material lacks current first-activation evidence.");
                requests.Add(cell, registry.CreateFirstActivationRequest(cell, expected, handoff));
            }
            else if (TryArchive(incoming, out var archive))
                requests.Add(cell, FireSimMaterialHandoffRequest.RestoreArchived(cell, expected, archive));
            else if ((active ??= IndexActive(snapshot)).TryGetValue(incoming, out int source))
            {
                requests.Add(cell, FireSimMaterialHandoffRequest.RestoreCaptured(cell, expected, incoming, source));
                pending.Enqueue(source); // Include source replacement in the same admission, including swaps.
            }
            else throw new InvalidOperationException("Known incoming material has no authoritative source or archive.");
        }
        return new(checked(snapshot.MaterialAuthority.LastAttemptToken + 1), requests.Values);
    }

    private static Dictionary<FireSimMaterialIdentity, int> IndexActive(FireSimSnapshot snapshot)
    {
        var active = new Dictionary<FireSimMaterialIdentity, int>();
        for (int i = 0; i < snapshot.TargetIds.Length; i++)
            if (snapshot.TargetIds[i] != 0) active.Add(new(snapshot.TargetIds[i], snapshot.SlotIds[i]), i);
        return active;
    }

    internal static List<int> ChangedCells(FireSimSnapshot snapshot, TimberbornNativeMaterialRegistry registry,
        TimberbornBaselineScan? scan)
    {
        // The checkpoint has already validated every target/slot pair. Visit sparse
        // desired owners directly, including births on previously empty cells.
        var desired = registry.DesiredCells;
        var changes = new List<int>();
        foreach (var pair in desired)
        {
            int i = pair.Key;
            if (pair.Value.Owner is { } owner &&
                (snapshot.TargetIds[i] != owner.TargetId || snapshot.SlotIds[i] != owner.SlotId))
                changes.Add(i);
        }

        ReadOnlySpan<ushort> cells = snapshot.Cells;
        ReadOnlySpan<uint> companion = snapshot.CompanionFields;
        ReadOnlySpan<uint> targets = snapshot.TargetIds;
        int start = scan?.AppendPrefixChanges(snapshot, registry, changes) ?? 0;
        for (int i = start; i < targets.Length; i++)
            if (TimberbornBaselineScan.RequiresBaselineChange(registry, cells, companion, targets, i))
                changes.Add(i);
        changes.Sort();
        return changes;
    }

    private void ValidateDesired(IEnumerable<TimberbornResolvedMaterialCell> cells,
        IReadOnlyDictionary<Guid, OwnedBodyRetention> owners, TimberbornNativeMaterialRegistry registry, HashSet<Guid> detachedHarvests)
    {
        _seen.EnsureCapacity(registry.DesiredCells.Count);
        _contributingOwners.EnsureCapacity(owners.Count);
        foreach (var cell in cells)
        {
            // Avoid boxing a collection enumerator for every occupied cell.
            var contributors = cell.Contributors;
            for (int i = 0; i < contributors.Count; i++)
            {
                var owner = contributors[i].Owner;
                _contributingOwners.Add(owner.EntityId);
                if (!owners.TryGetValue(owner.EntityId, out var retention) || retention != OwnedBodyRetention.RetainedBody ||
                    !registry.TryResolveOrigin(owner.TargetId, out var entity) || entity != owner.EntityId ||
                    !registry.IsSlotBound(owner.TargetId, owner.SlotId))
                    throw new InvalidOperationException("Every desired contributor requires its exact retained canonical native binding.");
            }
            if (cell.Owner is { } selected && !_seen.Add(new(selected.TargetId, selected.SlotId)))
                throw new InvalidOperationException("A desired material slot cannot occupy two cells.");
        }
        if (!_contributingOwners.SetEquals(owners.Where(pair => pair.Value == OwnedBodyRetention.RetainedBody && !detachedHarvests.Contains(pair.Key)).Select(pair => pair.Key)))
            throw new InvalidOperationException("Every retained native owner requires a desired projection, including wholly hidden owners; absence cannot imply suspension.");
    }

    private static Dictionary<FireSimMaterialIdentity, FireSimMaterialArchive> ReadAgreedArchives<TSimulator>(
        TimberbornMaterialBindingSnapshot bindings, FireSimSnapshot snapshot, TSimulator simulator,
        HashSet<FireSimMaterialIdentity> known) where TSimulator : IFireSimMaterialHandoffSimulator
    {
        var saved = snapshot.MaterialAuthority.Archives.ToDictionary(archive => archive.Identity);
        var available = new Dictionary<FireSimMaterialIdentity, FireSimMaterialArchive>();
        foreach (var entity in bindings.Entities)
        for (int i = 0; i < entity.Slots.Count; i++)
        {
            var identity = new FireSimMaterialIdentity(entity.TargetId, entity.Slots[i].SlotId);
            bool hasArchive = simulator.TryGetMaterialArchive(identity, out var archive);
            if (simulator.IsSlotKnown(identity) != known.Contains(identity) || hasArchive != saved.ContainsKey(identity))
                throw new InvalidOperationException("Coordinator material authority changed since the captured checkpoint.");
            if (!hasArchive) continue;
            var expected = saved[identity];
            if (archive.Identity != identity || archive.CaptureToken != expected.CaptureToken ||
                archive.SourceCellIndex != expected.SourceCellIndex || archive.PackedCell != expected.PackedCell || archive.Companion != expected.Companion)
                throw new InvalidOperationException("Coordinator archive differs from the complete checkpoint.");
            available.Add(identity, archive); // Keep the coordinator's exact single-use object, not a reconstructed DTO.
        }
        return available;
    }
}
