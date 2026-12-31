namespace Wildfire.Timberborn.Mapping;

/// <summary>Distinguish completed burned bodies from empty harvested remnants without rewriting material history.</summary>
internal static class TimberbornOwnedRemnantValidation
{
    internal const uint HarvestedStockGeneration = 1;
    internal static void RequireRetainedHarvestState(TimberbornMaterialBindingSnapshot bindings, TimberbornOwnedRestoreObservation observation)
    {
        // Bindings from a save may be unordered. Only harvested slots need
        // a lookup, and the observation guarantees unique, Guid-sorted states.
        foreach (var binding in bindings.Entities)
        for (int i = 0; i < binding.Slots.Count; i++)
        {
            if (binding.Slots[i].MaterialGeneration != HarvestedStockGeneration) continue;
            RequireHarvestedTree(binding.EntityId, observation);
            break;
        }
    }

    internal static void RequireHarvestedTree(Guid id, TimberbornOwnedRestoreObservation observation)
    {
        if (NativeFieldOrder.Find(observation.States, id, static s => s.EntityId) is { } state &&
            (state.Exclusion != TimberbornInitialCaptureExclusion.TreeLeftover || state.IsDead != true || !state.SupportsHarvestedTreeStock))
            throw new NotSupportedException("Harvested tree material cannot return to its original tree generation.");
    }

    internal static void RequireSupported(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot consequences) =>
        CaptureDetachedHarvests(observation, history, consequences);

    internal sealed record Plan(IReadOnlyList<TimberbornMaterialProjection> Projections, IReadOnlyCollection<Guid> DetachedHarvests,
        IReadOnlyCollection<Guid> FreshHarvests);

    internal static Plan CreatePlan(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot consequences)
    {
        var detached = CaptureDetachedHarvests(observation, history, consequences);
        var projections = CapturedProjections.Compile(observation, detached, out var harvested);
        return new(projections, detached, harvested);
    }

    internal static HashSet<Guid> CaptureDetachedHarvests(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot consequences)
    {
        // Only completed burn receipts need damage. Live rows normally follow
        // retained body order. A partial observation can have different positions.
        var rows = consequences.BurnDamageStates;
        Dictionary<string, int>? byKey = null;
        bool? ordered = null;
        return CaptureDetachedHarvests(observation, history, DamageAt);

        int? DamageAt(int ownerIndex, int bodyIndex)
        {
            var key = history.OwnerRows[ownerIndex].TargetKey.StableId;
            ordered ??= InRetainedOrder(history.OwnerRows, rows);
            if (ordered.Value && bodyIndex < rows.Count && rows[bodyIndex].TargetKey == key)
            {
#if WILDFIRE_VERIFY_PROJECTION
                if (Lookup(key) != rows[bodyIndex].DamageTaken)
                    throw new InvalidOperationException("Ordered remnant damage differs from the saved key lookup.");
#endif
                return rows[bodyIndex].DamageTaken;
            }

            return Lookup(key);
        }

        int? Lookup(string key)
        {
            byKey ??= rows.ToDictionary(e => e.TargetKey, e => e.DamageTaken, StringComparer.Ordinal);
            return byKey.TryGetValue(key, out int amount) ? amount : null;
        }
    }

    // Check every key before using positions. A duplicate anywhere, even
    // after the last remnant, must still fail in the dictionary lookup.
    private static bool InRetainedOrder(ReadOnlySpan<OwnedConsequenceOwner> owners,
        IReadOnlyList<TimberbornBurnDamagePersistenceEntry> rows)
    {
        bool contiguous = PublishedRows<TimberbornBurnDamagePersistenceEntry>.TryRead(rows, out var direct);
        int count = rows.Count, next = 0;
        foreach (var owner in owners)
        {
            if (owner.Retention != OwnedBodyRetention.RetainedBody) continue;
            if (next == count) return false;
            var row = contiguous ? direct[next] : rows[next];
            if (row.TargetKey != owner.TargetKey.StableId) return false;
            next++;
        }
        return next == count;
    }

    internal static HashSet<Guid> CaptureDetachedHarvests(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, Func<int, int, int?> damageAt)
    {
        var detached = new HashSet<Guid>();
        var states = observation.StateSpan;
        var trees = new TimberbornOwnedConsequenceSnapshot.RemnantReader(history, observation.RemnantSlots.Length);
        foreach (int index in observation.RemnantSlots)
        {
            var remnant = states[index];
            var (ownerIndex, profile, progress) = trees.ReadNext(remnant.EntityId);
            bool completedBurn = profile.Capacity > 0 && progress.DeathRequestSatisfied && progress.LeftoverRequestSatisfied &&
                progress.DesiredPresentation == OwnedCharredPresentation.BurnedLeftover &&
                damageAt(ownerIndex, index) == profile.Capacity;
            var body = observation.RetainedBodies[index];
            bool stocked = body.HasCapturedStock();
            if (completedBurn)
            {
                if (stocked)
                    throw new NotSupportedException("Completed burned tree cannot create a new harvest stock generation.");
                continue;
            }
            bool supported = stocked ? remnant.SupportsHarvestedTreeStock : remnant.SupportsEmptyTreeRemnant;
            if (!supported || body.YieldFacts.HasRemainingCuttableYield)
                throw new NotSupportedException("Native tree remnant needs completed burn receipts or verified empty native harvest state.");
            // Empty harvest archives the original slots without resetting damage.
            if (!stocked) detached.Add(remnant.EntityId);
        }
        return detached;
    }
}
