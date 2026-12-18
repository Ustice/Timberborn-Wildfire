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
        int next = 0;
        for (int i = 0; i < observation.States.Count; i++)
        {
            var state = observation.States[i];
            if (detached.Contains(state.EntityId)) continue;
            var body = observation.RetainedBodies[i];
            if (state.SupportsHarvestedTreeStock && state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover &&
                body.Inventories.Any(inventory => inventory.Stock.Count != 0))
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
        // Most remnants were cut. Only a completed burn can need damage
        // evidence. Share one index if more than one such tree is present.
        Dictionary<string, int>? damage = null;
        return CaptureDetachedHarvests(observation, history, ownerIndex =>
        {
            damage ??= consequences.BurnDamageStates.ToDictionary(e => e.TargetKey, e => e.DamageTaken, StringComparer.Ordinal);
            return damage.TryGetValue(history.Owners[ownerIndex].TargetKey.StableId, out int amount) ? amount : null;
        });
    }

    internal static HashSet<Guid> CaptureDetachedHarvests(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, Func<int, int?> damageAt)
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
                damageAt(ownerIndex) == profile.Capacity;
            var body = observation.RetainedBodies[index];
            if (completedBurn)
            {
                if (body.Inventories.Any(value => value.Stock.Count != 0))
                    throw new NotSupportedException("Completed burned tree cannot create a new harvest stock generation.");
                continue;
            }
            if (remnant.SupportsHarvestedTreeStock && body.Inventories.Any(value => value.Stock.Count != 0) &&
                body.Yields.All(value => value.Role != TimberbornCapturedYieldRole.Cuttable || value.ActualAmount == 0))
                continue;
            if (!remnant.SupportsEmptyTreeRemnant || body.Inventories.Any(value => value.Stock.Count != 0) ||
                body.Yields.Any(value => value.Role == TimberbornCapturedYieldRole.Cuttable && value.ActualAmount != 0))
                throw new NotSupportedException("Native tree remnant needs completed burn receipts or verified empty native harvest state.");
            detached.Add(remnant.EntityId); // Existing handoff archives the original slots; no SetFuel, new identity, or damage reset.
        }
        return detached;
    }
}
