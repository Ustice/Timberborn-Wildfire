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
            if (FindState(observation.States, binding.EntityId) is { } state &&
                (state.Exclusion != TimberbornInitialCaptureExclusion.TreeLeftover || state.IsDead != true || !state.SupportsHarvestedTreeStock))
                throw new NotSupportedException("Harvested tree material cannot return to its original tree generation.");
            break;
        }
    }

    private static TimberbornRetainedBodyObservation? FindState(
        IReadOnlyList<TimberbornRetainedBodyObservation> states, Guid id)
    {
        int low = 0, high = states.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            var state = states[middle];
            int order = state.EntityId.CompareTo(id);
            if (order == 0) return state;
            if (order < 0) low = middle + 1;
            else high = middle - 1;
        }
        return null; // A retained binding can outlive its native owner.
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
        if (!observation.States.Any(state => state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover))
            return new();
        return CaptureDetachedHarvests(observation, history.Owners.ToDictionary(owner => owner.EntityId),
            history.Natural.ToDictionary(progress => progress.EntityId),
            consequences.BurnDamageStates.ToDictionary(entry => entry.TargetKey, entry => entry.DamageTaken, StringComparer.Ordinal));
    }

    internal static HashSet<Guid> CaptureDetachedHarvests(TimberbornOwnedRestoreObservation observation,
        IReadOnlyDictionary<Guid, OwnedConsequenceOwner> owners, IReadOnlyDictionary<Guid, OwnedNaturalProgress> natural,
        IReadOnlyDictionary<string, int> damage)
    {
        var detached = new HashSet<Guid>();
        for (int index = 0; index < observation.States.Count; index++)
        {
            var remnant = observation.States[index];
            if (remnant.Exclusion != TimberbornInitialCaptureExclusion.TreeLeftover) continue;
            if (!owners.TryGetValue(remnant.EntityId, out var owner) || owner.Family != NativeBurnTargetFamily.Tree ||
                owner.Retention != OwnedBodyRetention.RetainedBody || owner.Profile is not { } profile ||
                !natural.TryGetValue(remnant.EntityId, out var progress))
                throw new NotSupportedException("Native tree remnant requires its original retained tree accounting.");
            bool completedBurn = profile.Capacity > 0 && damage.TryGetValue(owner.TargetKey.StableId, out int amount) && amount == profile.Capacity &&
                progress.DeathRequestSatisfied && progress.LeftoverRequestSatisfied &&
                progress.DesiredPresentation == OwnedCharredPresentation.BurnedLeftover;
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
