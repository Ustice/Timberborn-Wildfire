namespace Wildfire.Timberborn.Qa;

// Keep only counts and an identity token. A query must never keep the previous
// settlement, its target dictionary or a plant's footprint alive.
internal sealed class PlantRegistrationSurvey
{
    private TimberbornBurnDamageService.DamageRevision? _revision;
    private (TimberbornCropBurnTargetRegistrationSummary Crops, TimberbornTreeBurnTargetRegistrationSummary Trees) _counts;

    internal (TimberbornCropBurnTargetRegistrationSummary Crops, TimberbornTreeBurnTargetRegistrationSummary Trees)
        Read(TimberbornBurnDamageService? damage)
    {
        if (damage is null) return default;
        var revision = damage.CurrentDamageRevision;
        if (revision == _revision) return _counts;

        var targets = damage.States.Values;
        _counts = (TimberbornCropBurnTargetClassifier.SummarizeRegisteredTargets(targets),
            TimberbornTreeBurnTargetClassifier.SummarizeRegisteredTargets(targets));
        _revision = revision;
        return _counts;
    }
}
