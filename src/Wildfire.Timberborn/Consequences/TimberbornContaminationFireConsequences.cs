using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public readonly record struct TimberbornContaminationFireConsequenceSummary(
    int ContaminatedAffectedMapCellCount,
    int BadwaterWaterLikeMapCellCount,
    int ContaminatedWaterLikeMapCellCount,
    int BadwaterSuppressionInputCellCount,
    int ContaminatedWaterSuppressionInputCellCount,
    int NativeDecontaminationAttemptCount)
{
    public static readonly TimberbornContaminationFireConsequenceSummary Empty = new(
        ContaminatedAffectedMapCellCount: 0,
        BadwaterWaterLikeMapCellCount: 0,
        ContaminatedWaterLikeMapCellCount: 0,
        BadwaterSuppressionInputCellCount: 0,
        ContaminatedWaterSuppressionInputCellCount: 0,
        NativeDecontaminationAttemptCount: 0);

    public string ToLogToken()
    {
        return "wildfire_timberborn_contamination_fire_consequences " +
            $"contaminated_affected_map_cells={ContaminatedAffectedMapCellCount} " +
            $"badwater_water_like_map_cells={BadwaterWaterLikeMapCellCount} " +
            $"contaminated_water_like_map_cells={ContaminatedWaterLikeMapCellCount} " +
            $"badwater_suppression_inputs={BadwaterSuppressionInputCellCount} " +
            $"contaminated_water_suppression_inputs={ContaminatedWaterSuppressionInputCellCount} " +
            $"native_decontamination_attempts={NativeDecontaminationAttemptCount}";
    }
}

public static class TimberbornContaminationFireConsequenceTelemetry
{
    public static TimberbornContaminationFireConsequenceSummary Summarize(
        FireGrid grid,
        IEnumerable<TimberbornCellSource> sources,
        IReadOnlyList<TimberbornImportedFieldTarget> importedTargets)
    {
        if (sources is null)
        {
            throw new ArgumentNullException(nameof(sources));
        }

        if (importedTargets is null)
        {
            throw new ArgumentNullException(nameof(importedTargets));
        }

        // Several observations can describe one wet cell. The two flags overlap.
        var badwater = new HashSet<int>();
        var contaminated = new HashSet<int>();
        foreach (var source in sources)
        {
            if (source.Water is not { Water: > 0 } water) continue;
            var (x, y, z) = source.Coordinates;
            int index = grid.ToIndex(x, y, z);
            if (water.IsBadwater) badwater.Add(index);
            if (water.IsContaminated) contaminated.Add(index);
        }

        int affected = importedTargets.Count(static target =>
            target.SoilContamination > 0 && IsBurnableImportedTarget(target));
        return new TimberbornContaminationFireConsequenceSummary(
            ContaminatedAffectedMapCellCount: affected,
            BadwaterWaterLikeMapCellCount: badwater.Count,
            ContaminatedWaterLikeMapCellCount: contaminated.Count,
            BadwaterSuppressionInputCellCount: 0,
            ContaminatedWaterSuppressionInputCellCount: 0,
            NativeDecontaminationAttemptCount: 0);
    }

    private static bool IsBurnableImportedTarget(TimberbornImportedFieldTarget target)
    {
        return PackedCell.Terrain(target.InitialCell) == 1 &&
            PackedCell.Fuel(target.InitialCell) > 0 &&
            PackedCell.Flammability(target.InitialCell) > 0 &&
            target.MaterialClass is WildfireMaterialClass.Tree or
                WildfireMaterialClass.Vegetation or
                WildfireMaterialClass.Brush or
                WildfireMaterialClass.Crop or
                WildfireMaterialClass.Building or
                WildfireMaterialClass.Storage;
    }
}
