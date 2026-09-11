namespace Wildfire.Timberborn.Mapping;

/// <summary>Only completed owned burn history can authorize its retained native tree remnant.</summary>
internal static class TimberbornOwnedRemnantValidation
{
    internal static void RequireSupported(TimberbornOwnedRestoreObservation observation,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot consequences)
    {
        var remnants = observation.States.Where(state => state.Exclusion == TimberbornInitialCaptureExclusion.TreeLeftover).ToArray();
        if (remnants.Length == 0) return;
        var owners = history.Owners.ToDictionary(owner => owner.EntityId);
        var natural = history.Natural.ToDictionary(progress => progress.EntityId);
        var damage = consequences.BurnDamageStates.ToDictionary(entry => entry.TargetKey, StringComparer.Ordinal);
        foreach (var remnant in remnants)
        {
            if (!owners.TryGetValue(remnant.EntityId, out var owner) || owner.Family != NativeBurnTargetFamily.Tree ||
                owner.Retention != OwnedBodyRetention.RetainedBody || owner.Profile is not { Capacity: > 0 } profile ||
                !damage.TryGetValue(owner.TargetKey.StableId, out var entry) || entry.DamageTaken != profile.Capacity ||
                !natural.TryGetValue(remnant.EntityId, out var progress) ||
                !progress.DeathRequestSatisfied || !progress.LeftoverRequestSatisfied ||
                progress.DesiredPresentation != OwnedCharredPresentation.BurnedLeftover)
                throw new NotSupportedException("Native tree remnant requires exhausted owned body accounting and completed burn receipts; harvest cannot erase retained material.");
        }
    }
}
