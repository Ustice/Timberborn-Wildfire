namespace Wildfire.Timberborn.Mapping;

/// <summary>Distinguish completed burned bodies from empty harvested remnants without rewriting material history.</summary>
internal static class TimberbornOwnedRemnantValidation
{
    internal static void RequireSupported(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot consequences) =>
        CaptureDetachedHarvests(observation, history, consequences);

    internal sealed record Plan(IReadOnlyList<TimberbornMaterialProjection> Projections, IReadOnlyCollection<Guid> DetachedHarvests);

    internal static Plan CreatePlan(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot consequences)
    {
        var detached = CaptureDetachedHarvests(observation, history, consequences);
        return new(observation.RetainedBodies.Where(body => !detached.Contains(body.EntityId))
            .Select(TimberbornMaterialProjectionCompiler.Compile).ToArray(), detached);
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
            if (completedBurn) continue;
            var body = observation.RetainedBodies.Single(value => value.EntityId == remnant.EntityId);
            if (!remnant.SupportsEmptyTreeRemnant || body.Inventories.Any(value => value.Stock.Count != 0) ||
                body.Yields.Any(value => value.Role == TimberbornCapturedYieldRole.Cuttable && value.ActualAmount != 0))
                throw new NotSupportedException("Native tree remnant needs completed burn receipts or verified empty native harvest state.");
            detached.Add(remnant.EntityId); // Existing handoff archives the original slots; no SetFuel, new identity, or damage reset.
        }
        return detached;
    }
}
