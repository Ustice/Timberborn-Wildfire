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
            if (NativeFieldOrder.Find(observation.States, binding.EntityId, static s => s.EntityId) is { } state &&
                (state.Exclusion != TimberbornInitialCaptureExclusion.TreeLeftover || state.IsDead != true || !state.SupportsHarvestedTreeStock))
                throw new NotSupportedException("Harvested tree material cannot return to its original tree generation.");
            break;
        }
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
        // Restore observations require paired states and bodies in canonical ID order.
        var harvested = new HashSet<Guid>();
        var projections = new TimberbornMaterialProjection[observation.RetainedBodies.Count - detached.Count];
        var states = observation.StateSpan;
        int next = 0;
        for (int i = 0; i < states.Length; i++)
        {
            var state = states[i];
            bool remnant = state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover;
            if (remnant && detached.Contains(state.EntityId)) continue;
            var body = observation.RetainedBodies[i];
            if (remnant && state.SupportsHarvestedTreeStock && HasStock(body))
            {
                harvested.Add(state.EntityId);
                projections[next++] = TimberbornHarvestedTreeMaterial.Compile(body);
            }
            else projections[next++] = body.Material;
        }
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
            var key = history.Owners[ownerIndex].TargetKey.StableId;
            ordered ??= InRetainedOrder(history.Owners, rows);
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
    private static bool InRetainedOrder(IReadOnlyList<OwnedConsequenceOwner> owners,
        IReadOnlyList<TimberbornBurnDamagePersistenceEntry> rows)
    {
        int next = 0;
        for (int i = 0; i < owners.Count; i++)
        {
            var owner = owners[i];
            if (owner.Retention != OwnedBodyRetention.RetainedBody) continue;
            if (next == rows.Count || rows[next++].TargetKey != owner.TargetKey.StableId) return false;
        }
        return next == rows.Count;
    }

    private static bool HasStock(TimberbornInitialMaterialBody body)
    {
        for (int i = 0; i < body.Inventories.Count; i++)
            if (body.Inventories[i].Stock.Count != 0) return true;
        return false;
    }

    internal static HashSet<Guid> CaptureDetachedHarvests(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, Func<int, int, int?> damageAt)
    {
        var detached = new HashSet<Guid>();
        var states = observation.StateSpan;
        for (int index = 0; index < states.Length; index++)
        {
            var remnant = states[index];
            if (remnant.Exclusion != TimberbornInitialCaptureExclusion.TreeLeftover) continue;
            int ownerIndex = NativeFieldOrder.IndexOf(history.Owners, remnant.EntityId, static o => o.EntityId);
            var owner = ownerIndex >= 0 ? history.Owners[ownerIndex] : null;
            var progress = NativeFieldOrder.Find(history.Natural, remnant.EntityId, static p => p.EntityId);
            if (owner is not { Family: NativeBurnTargetFamily.Tree, Retention: OwnedBodyRetention.RetainedBody,
                    Profile: { } profile } || progress is null)
                throw new NotSupportedException("Native tree remnant requires its original retained tree accounting.");
            bool completedBurn = profile.Capacity > 0 && progress.DeathRequestSatisfied && progress.LeftoverRequestSatisfied &&
                progress.DesiredPresentation == OwnedCharredPresentation.BurnedLeftover &&
                damageAt(ownerIndex, index) == profile.Capacity;
            var body = observation.RetainedBodies[index];
            bool stocked = HasStock(body);
            if (completedBurn)
            {
                if (stocked)
                    throw new NotSupportedException("Completed burned tree cannot create a new harvest stock generation.");
                continue;
            }
            bool supported = stocked ? remnant.SupportsHarvestedTreeStock : remnant.SupportsEmptyTreeRemnant;
            if (!supported || body.Yields.Any(value => value.Role == TimberbornCapturedYieldRole.Cuttable && value.ActualAmount != 0))
                throw new NotSupportedException("Native tree remnant needs completed burn receipts or verified empty native harvest state.");
            // Empty harvest archives the original slots without resetting damage.
            if (!stocked) detached.Add(remnant.EntityId);
        }
        return detached;
    }
}
