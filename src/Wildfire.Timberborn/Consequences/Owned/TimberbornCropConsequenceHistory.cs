namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornCropBurnConsequenceSink
{
    // Round-trip old OWNED4 history without replaying the retired drought action.
    private readonly HashSet<TimberbornBurnDamageTargetKey> _legacyDryRequests = new();
    private readonly Dictionary<TimberbornBurnDamageTargetKey, OwnedCharredPresentation> _restoredPresentation = new();
    // These receipts are append-only during a delivery, including native
    // requests that were already satisfied. Yield changes are reported separately.
    internal (int Deaths, int Leftovers, int Visuals) PresentationReceipts =>
        (_killedTargets.Count, _leftoverTargets.Count, _burnedVisualTargets.Count);

    internal OwnedNaturalProgress CaptureProgress(OwnedConsequenceOwner owner)
    {
        var key = owner.TargetKey;
        var presentation = _leftoverTargets.Contains(key) ? OwnedCharredPresentation.BurnedLeftover :
            _burnedVisualTargets.Contains(key) ? OwnedCharredPresentation.BurnedBody : _restoredPresentation.GetValueOrDefault(key);
        return new(owner.EntityId, _appliedYieldLossByTarget.GetValueOrDefault(key), _legacyDryRequests.Contains(key),
            _killedTargets.Contains(key), _leftoverTargets.Contains(key), presentation);
    }
    internal void RecordRehydratedPresentation(OwnedConsequenceOwner owner, OwnedPresentationResult result)
    {
        if (result is OwnedPresentationResult.Applied or OwnedPresentationResult.AlreadySatisfied)
            _burnedVisualTargets.Add(owner.TargetKey);
    }
    internal void RestoreProgress(OwnedConsequenceOwner owner, OwnedNaturalProgress progress)
    {
        var key = owner.TargetKey;
        if (progress.AppliedYieldLoss > 0) _appliedYieldLossByTarget.Add(key, progress.AppliedYieldLoss);
        if (progress.DryRequestSatisfied) _legacyDryRequests.Add(key);
        if (progress.DeathRequestSatisfied) _killedTargets.Add(key);
        if (progress.LeftoverRequestSatisfied) _leftoverTargets.Add(key);
        if (progress.DesiredPresentation != OwnedCharredPresentation.None)
            _restoredPresentation.Add(key, progress.DesiredPresentation);
        // Applied renderer cache stays empty. Presentation rehydration never replays compound native effects.
    }
}
