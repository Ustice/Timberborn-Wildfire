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
        var harvested = observation.States.Where(state => state.SupportsHarvestedTreeStock &&
            state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover && !detached.Contains(state.EntityId) &&
            observation.RetainedBodies.Single(body => body.EntityId == state.EntityId).Inventories.Any(inventory => inventory.Stock.Count != 0))
            .Select(state => state.EntityId).ToHashSet();
        return new(observation.RetainedBodies.Where(body => !detached.Contains(body.EntityId))
            .Select(body => harvested.Contains(body.EntityId) ? CompileHarvest(body) : TimberbornMaterialProjectionCompiler.Compile(body)).ToArray(),
            detached, harvested);
    }

    private static TimberbornMaterialProjection CompileHarvest(TimberbornInitialMaterialBody body)
    {
        var ground = body.Footprint.Where(slot => slot.LocalCoordinates.Z == 0).ToArray();
        if (ground.Length != 1 || body.Inventories.Count != 1 || body.Inventories[0].Declaration.Role != TimberbornNativeInventoryRole.GoodStack)
            throw new NotSupportedException("Harvested tree stock requires one native ground cell and its exact ground inventory.");
        var parts = body.Inventories[0].Stock.Select(good => good.ResourceId).Distinct(StringComparer.Ordinal).Select(good =>
        {
            TimberbornMaterialProjectionCompiler.RequireGood(good);
            return TimberbornMaterialPart.StoredGood(good);
        }).ToArray();
        return new(body.EntityId, ground, parts, HarvestedStockGeneration);
    }

    private static HashSet<Guid> CaptureDetachedHarvests(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot consequences)
    {
        var detached = new HashSet<Guid>();
        var remnants = observation.States.Where(state => state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover).ToArray();
        if (remnants.Length == 0) return detached;
        var owners = history.Owners.ToDictionary(owner => owner.EntityId);
        var natural = history.Natural.ToDictionary(progress => progress.EntityId);
        var damage = consequences.BurnDamageStates.ToDictionary(entry => entry.TargetKey, StringComparer.Ordinal);
        foreach (var remnant in remnants)
        {
            if (!owners.TryGetValue(remnant.EntityId, out var owner) || owner.Family != NativeBurnTargetFamily.Tree ||
                owner.Retention != OwnedBodyRetention.RetainedBody || owner.Profile is not { Capacity: > 0 } profile ||
                !natural.TryGetValue(remnant.EntityId, out var progress))
                throw new NotSupportedException("Native tree remnant requires its original retained tree accounting.");
            bool completedBurn = damage.TryGetValue(owner.TargetKey.StableId, out var entry) && entry.DamageTaken == profile.Capacity &&
                progress.DeathRequestSatisfied && progress.LeftoverRequestSatisfied &&
                progress.DesiredPresentation == OwnedCharredPresentation.BurnedLeftover;
            var body = observation.RetainedBodies.Single(value => value.EntityId == remnant.EntityId);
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
