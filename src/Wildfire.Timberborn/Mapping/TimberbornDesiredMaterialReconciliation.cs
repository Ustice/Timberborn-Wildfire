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
    // One planner per guarded session. Scratch storage and indexes of
    // immutable cells survive a call. Permissions and snapshots expire.
    private readonly MaterialPlanOwners _owners = new();
    private readonly HashSet<FireSimMaterialIdentity> _known = new();
    private bool _planning;

    internal static FireSimMaterialHandoffBatch? Plan(TimberbornNativeMaterialRegistry registry,
        IReadOnlyDictionary<Guid, OwnedBodyRetention> canonicalOwners, IFireSimSnapshotSimulator simulator,
        IReadOnlyCollection<Guid> freshEligibleOwners) => Plan(registry, canonicalOwners, simulator, freshEligibleOwners, Array.Empty<Guid>());

    // This permission is derived from the same settled native observation as desired projections,
    // never inferred from missing projection, empty public yield, or a saved caller-supplied list.
    internal static FireSimMaterialHandoffBatch? Plan(TimberbornNativeMaterialRegistry registry,
        IReadOnlyDictionary<Guid, OwnedBodyRetention> canonicalOwners, IFireSimSnapshotSimulator simulator,
        IReadOnlyCollection<Guid> freshEligibleOwners, IReadOnlyCollection<Guid> detachedHarvestOwners) =>
        new TimberbornDesiredMaterialReconciliation().PlanCore(registry, canonicalOwners,
            simulator, freshEligibleOwners, detachedHarvestOwners, null,
            () => FireSimSnapshotValidation.CaptureIndependent(simulator));

    // Independent callers supply every permission. The native session supplies
    // just the verified harvests and the observation behind this registry.
    // Both paths require a final simulator recheck before publication.
    internal FireSimMaterialHandoffBatch? PlanCaptured(TimberbornNativeMaterialRegistry registry,
        IEnumerable<KeyValuePair<Guid, OwnedBodyRetention>> canonicalOwners, IFireSimSnapshotSimulator simulator,
        FireSimSnapshot snapshot, IReadOnlyCollection<Guid> freshEligibleOwners, IReadOnlyCollection<Guid> detachedHarvestOwners,
        TimberbornOwnedRestoreObservation? current = null)
    {
        if (_planning) throw new InvalidOperationException("Material planning cannot reenter the same session.");
        _planning = true;
        try
        {
            return PlanCore(registry, canonicalOwners, simulator, freshEligibleOwners, detachedHarvestOwners, current, () => snapshot);
        }
        finally
        {
            _owners.Clear();
            _known.Clear();
            _planning = false;
        }
    }

    // Check growth and yield only for a never-activated slot. Harvested
    // stock can also have independent evidence from remnant validation.
    private bool CanActivate(Guid id, uint target, TimberbornOwnedRestoreObservation? current) =>
        _owners.CanActivate(target) || current?.CanActivate(id) == true;

#if WILDFIRE_VERIFY_PROJECTION
    private void VerifyActivation(TimberbornOwnedRestoreObservation current, TimberbornMaterialBindingSnapshot bindings,
        IReadOnlyCollection<Guid> harvests)
    {
        var eligible = current.CaptureFreshEligibleOwners().ToHashSet();
        eligible.UnionWith(harvests);
        foreach (var binding in bindings.Entities)
            if (CanActivate(binding.EntityId, binding.TargetId, current) != eligible.Remove(binding.EntityId))
                throw new InvalidOperationException("First activation differs from the full observation.");
        if (eligible.Count != 0) throw new InvalidOperationException("An eligible owner has no binding.");
    }
#endif

    private FireSimMaterialHandoffBatch? PlanCore(TimberbornNativeMaterialRegistry registry,
        IEnumerable<KeyValuePair<Guid, OwnedBodyRetention>> canonicalOwners, IFireSimSnapshotSimulator simulator,
        IReadOnlyCollection<Guid> freshEligibleOwners, IReadOnlyCollection<Guid> detachedHarvestOwners,
        TimberbornOwnedRestoreObservation? current, Func<FireSimSnapshot> capture)
    {
        if (registry is null) throw new ArgumentNullException(nameof(registry));
        if (canonicalOwners is null) throw new ArgumentNullException(nameof(canonicalOwners));
        if (simulator is null) throw new ArgumentNullException(nameof(simulator));
        if (simulator is not IFireSimMaterialHandoffSimulator handoff)
            throw new NotSupportedException("Desired material planning requires handoff capability on the same snapshot simulator.");
        if (freshEligibleOwners is null) throw new ArgumentNullException(nameof(freshEligibleOwners));
        if (detachedHarvestOwners is null) throw new ArgumentNullException(nameof(detachedHarvestOwners));
        if (current is not null)
        {
            current.RequireSupportedCurrentWorld();
            foreach (var id in detachedHarvestOwners)
                if (current.CanActivate(id))
                    throw new ArgumentException("Detached owners cannot activate fresh material.");
        }
        var bindings = registry.CaptureBindings();
        _owners.Prepare(registry, bindings.Entities, canonicalOwners, freshEligibleOwners, detachedHarvestOwners);
#if WILDFIRE_VERIFY_PROJECTION
        if (current is not null) VerifyActivation(current, bindings, freshEligibleOwners);
#endif
        if (simulator.SnapshotCapability != FireSimSnapshotCapability.CompleteMaterialHistory)
            throw new NotSupportedException("Desired material planning requires complete GPU history.");
        var snapshot = capture();
        if (registry.Grid != snapshot.Grid || snapshot.Grid != new FireGrid(handoff.Width, handoff.Height, handoff.Depth))
            throw new ArgumentException("Desired native and actual simulator grids must have identical dimensions.");
        if (!ReferenceEquals(bindings, registry.CaptureBindings()))
            throw new InvalidOperationException("Material bindings changed during capture.");

        // Only a borrowed field is locked against writes throughout this call.
        // The worker sees the published registry, never the simulator.
        bool borrowed = simulator is TimberbornComputeFireSimulator compute && compute.IsPlanningSnapshot(snapshot);
        var desired = registry.DesiredCells;
        var scan = (simulator as TimberbornComputeFireSimulator)?.BaselineScan;
        var changes = CheckedChanges(_owners, snapshot, registry, scan,
            borrowed && desired.Count >= 4096 && Environment.ProcessorCount > 3);

        // Independent snapshots must agree with the backend on every identity
        // before even an empty change list can be accepted.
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
            var result = ReadAgreedArchives(bindings, snapshot, handoff, _known);
            if (!ReferenceEquals(bindings, registry.CaptureBindings()))
                throw new InvalidOperationException("Material bindings changed during archive validation.");
            return result;
        }
        bool IsKnown(FireSimMaterialIdentity slot) =>
            borrowed ? handoff.IsSlotKnown(slot) : _known.Contains(slot);
        bool TryArchive(FireSimMaterialIdentity slot, out FireSimMaterialArchive value) =>
            archives is null ? handoff.TryGetMaterialArchive(slot, out value) : archives.TryGetValue(slot, out value!);

#if WILDFIRE_VERIFY_PROJECTION || WILDFIRE_AUDIT_FIELD_DELTAS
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
                if (!CanActivate(owner.EntityId, owner.TargetId, current))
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

    // A borrowed field is locked through the end of planning. The worker owns
    // only the permission table and reads published registry values. The game
    // thread keeps the snapshot and the between-frame scan. Join before using
    // any permission or clearing the table, including on a failed comparison.
    internal static List<int> CheckedChanges(MaterialPlanOwners owners, FireSimSnapshot snapshot,
        TimberbornNativeMaterialRegistry registry, TimberbornBaselineScan? scan, bool parallel)
    {
        if (!parallel)
        {
            ValidateKnownSlots(snapshot, registry);
            owners.ValidateDesired(registry);
            return ChangedCells(snapshot, registry, scan);
        }

        var validation = Task.Run(() => owners.ValidateDesired(registry));
        List<int> changes;
        try
        {
            ValidateKnownSlots(snapshot, registry);
            changes = ChangedCells(snapshot, registry, scan);
        }
        catch (Exception comparisonFailure)
        {
            PlanningWorker.DrainOnFailure(validation, comparisonFailure);
            throw;
        }
        validation.GetAwaiter().GetResult();
        return changes;
    }

    // Include archived slots. Even a plan with no changes must reject an
    // identity missing from the native registry.
    internal static void ValidateKnownSlots(FireSimSnapshot snapshot, TimberbornNativeMaterialRegistry registry)
    {
        foreach (var identity in snapshot.MaterialAuthority.KnownSlots)
            if (!registry.IsSlotBound(identity.TargetId, identity.SlotId))
                throw new ArgumentException("Every simulator material identity requires an exact retained native Guid/local-slot binding.");
    }

    internal static List<int> ChangedCells(FireSimSnapshot snapshot, TimberbornNativeMaterialRegistry registry,
        TimberbornBaselineScan? scan)
    {
        var changes = new List<int>();
        if (scan?.ChangedFootprints(snapshot, registry) is { } affected)
        {
            // Every other cell still has its matched owner or static baseline.
            foreach (int i in affected)
            {
                bool changed = registry.DesiredCells.TryGetValue(i, out var cell) && cell.Owner is { } owner
                    ? !owner.MatchesSlot(snapshot, i)
                    : TimberbornBaselineScan.RequiresBaselineChange(registry, snapshot.Cells,
                        snapshot.CompanionFields, snapshot.TargetIds, i);
                if (changed) changes.Add(i);
            }
        }
        else
        {
            // Without a complete match, check every desired slot for births and
            // moves. The baseline pass catches departures and terrain changes.
            foreach (var pair in registry.DesiredCells)
                if (pair.Value.Owner is { } owner && !owner.MatchesSlot(snapshot, pair.Key))
                    changes.Add(pair.Key);
            AppendBaselineChanges(snapshot, registry, scan, changes);
        }
        changes.Sort();
        return changes;
    }

    private static void AppendBaselineChanges(FireSimSnapshot snapshot, TimberbornNativeMaterialRegistry registry,
        TimberbornBaselineScan? scan, List<int> changes)
    {
        ReadOnlySpan<ushort> cells = snapshot.Cells;
        ReadOnlySpan<uint> companion = snapshot.CompanionFields;
        ReadOnlySpan<uint> targets = snapshot.TargetIds;
        int start = scan?.AppendPrefixChanges(snapshot, registry, changes) ?? 0;
        for (int i = start; i < targets.Length; i++)
            if (TimberbornBaselineScan.RequiresBaselineChange(registry, cells, companion, targets, i))
                changes.Add(i);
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
