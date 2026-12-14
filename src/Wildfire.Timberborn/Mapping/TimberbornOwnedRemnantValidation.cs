namespace Wildfire.Timberborn.Mapping;

/// <summary>Distinguish completed burned bodies from empty harvested remnants without rewriting material history.</summary>
internal static class TimberbornOwnedRemnantValidation
{
    internal const uint HarvestedStockGeneration = 1;
    internal static void RequireRetainedHarvestState(TimberbornMaterialBindingSnapshot bindings, TimberbornOwnedRestoreObservation observation)
    {
        var states = observation.States.ToDictionary(state => state.EntityId);
        foreach (var binding in bindings.Entities.Where(binding => binding.Slots.Any(slot => slot.MaterialGeneration == HarvestedStockGeneration)))
            if (states.TryGetValue(binding.EntityId, out var state) &&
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
        // Restore observations require paired states and bodies in canonical ID order.
        var harvested = observation.States.Where((state, index) => state.SupportsHarvestedTreeStock &&
            state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover && !detached.Contains(state.EntityId) &&
            observation.RetainedBodies[index].Inventories.Any(inventory => inventory.Stock.Count != 0))
            .Select(state => state.EntityId).ToHashSet();
        return new(observation.RetainedBodies.Where(body => !detached.Contains(body.EntityId))
            .Select(body => harvested.Contains(body.EntityId) ? TimberbornHarvestedTreeMaterial.Compile(body) : body.Material).ToArray(),
            detached, harvested);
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
