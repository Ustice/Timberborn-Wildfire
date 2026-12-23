namespace Wildfire.Timberborn.Qa;

// Keep only counts and an identity token. A query must never keep the previous
// settlement, its target dictionary or a plant's footprint alive.
internal sealed class PlantRegistrationSurvey
{
    internal readonly record struct Counts(
        TimberbornCropBurnTargetRegistrationSummary Crops,
        TimberbornTreeBurnTargetRegistrationSummary Trees);

    private TimberbornBurnDamageService.DamageRevision? _revision;
    private Counts _counts;

    internal Counts Read(TimberbornBurnDamageService? damage)
    {
        if (damage is null) return default;
        var revision = damage.CurrentDamageRevision;
        if (revision == _revision) return _counts;

        _counts = CountPlants(damage);
        _revision = revision;
        return _counts;
    }

    private static Counts CountPlants(TimberbornBurnDamageService damage)
    {
        var targets = damage.States.Values;
        int totalCells = 0, crops = 0, cropCells = 0, trees = 0, treeCells = 0;
        foreach (var target in targets)
        {
            int cells = target.OwnedCellIndices.Count;
            totalCells += cells;
            if (TimberbornCropBurnTargetClassifier.IsCropOrHarvestable(target))
            {
                crops++;
                cropCells += cells;
            }
            else if (TimberbornTreeBurnTargetClassifier.IsTreeOrCuttable(target))
            {
                trees++;
                treeCells += cells;
            }
        }

        // One active owner per cell. If every footprint entry has its own cell,
        // the sums above are already distinct. Suspended or overlapping targets
        // can break that equality, so count distinct cells per category there.
        if (totalCells == damage.LastRegistrationSummary.OwnedCellCount)
            return new(new(crops, cropCells), new(trees, treeCells));

        return new(TimberbornCropBurnTargetClassifier.SummarizeRegisteredTargets(targets),
            TimberbornTreeBurnTargetClassifier.SummarizeRegisteredTargets(targets));
    }
}
