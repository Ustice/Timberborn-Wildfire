using Wildfire.Core;
using FieldTarget = Wildfire.Timberborn.Runtime.TimberbornImportedFieldTarget;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;

namespace Wildfire.Timberborn.Qa;

// A view of one import. A controller can outlive this field, so each
// command reads the current targets before choosing cells.
internal readonly struct QaImportedTargets
{
    private static readonly HashSet<WildfireMaterialClass> BurnableMaterials = new()
    {
        WildfireMaterialClass.Tree, WildfireMaterialClass.Vegetation, WildfireMaterialClass.Crop,
        WildfireMaterialClass.Building, WildfireMaterialClass.Storage,
    };

    private readonly IReadOnlyList<FieldTarget> _cells;

    internal QaImportedTargets(IReadOnlyList<FieldTarget> cells) => _cells = cells;

    internal FieldTarget? At(int index)
    {
        // The runtime emits occupied cells in strictly increasing grid order.
        // A lodge can own many cells missing from this sparse import.
        int low = 0, high = _cells.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            var cell = _cells[middle];
            if (cell.CellIndex == index) return cell;
            if (cell.CellIndex < index) low = middle + 1;
            else high = middle - 1;
        }
        return null;
    }

    internal FieldTarget Ignition(FireGrid grid, string selector)
    {
        var candidates = Matching(selector);
        var (selected, kind) = selector switch
        {
            Selectors.CenterTree => (NearestCenter(candidates, grid), "center tree"),
            Selectors.ContaminatedTree => (MostContaminated(candidates), "contaminated tree"),
            _ => (FirstInGrid(candidates), "burnable"),
        };
        return selected ?? throw new InvalidOperationException(
            $"No imported {kind} field target was found for QA delta stimulus selector '{selector}'.");
    }

    internal FieldTarget TaintedAsh(string selector) =>
        MostContaminated(Matching(selector)) ?? throw new InvalidOperationException(
            $"No imported burnable field target was found for QA tainted ash selector '{selector}'.");

    // Reject impossible requests before reading the settlement. A valid
    // request can still find no suitable cells in the current import.
    internal static bool SupportsWaterSuppression(string selector) =>
        Selectors.IsKnown(selector) && BurnableMaterials.Any(Selectors.MaterialFilter(selector));

    internal FieldTarget WaterSuppression(string selector) =>
        FirstInGrid(Matching(selector).Where(CanAddWater)) ?? throw new InvalidOperationException(
            $"No imported burnable field target without maximum water was found for QA water suppression selector '{selector}'.");

    internal FieldTarget AshWater(string target)
    {
        var candidates = _cells.Where(IsBurnable).Where(CanAddWater);
        var selected = target == TimberbornQaAshWaterStimulusTargets.Tainted
            ? MostContaminated(candidates)
            : FirstInGrid(candidates);
        return selected ?? throw new InvalidOperationException(
            $"No imported burnable field target without maximum water was found for QA ash-water target '{target}'.");
    }

    internal IEnumerable<FieldTarget> IgnitionCluster(FireGrid grid, int center, bool forceBurn)
    {
        var (x, y, z) = grid.FromIndex(center);
        int radius = forceBurn ? 1 : 2;
        return _cells.Where(IsBurnable)
            .Where(cell => Math.Abs(cell.X - x) <= radius && Math.Abs(cell.Y - y) <= radius && Math.Abs(cell.Z - z) <= 1)
            .OrderBy(cell => Math.Abs(cell.X - x) + Math.Abs(cell.Y - y) + Math.Abs(cell.Z - z))
            .ThenBy(cell => cell.CellIndex)
            .Take(forceBurn ? 9 : 25);
    }

    private IEnumerable<FieldTarget> Matching(string selector)
    {
        var matches = Selectors.MaterialFilter(selector);
        return _cells.Where(IsBurnable)
            .Where(cell => matches(cell.MaterialClass))
            .Where(cell => selector != Selectors.ContaminatedTree || cell.SoilContamination > 0);
    }

    private static bool CanAddWater(FieldTarget cell) => PackedCell.Water(cell.InitialCell) < QaWaterSuppressionWater;

    internal static bool IsBurnable(FieldTarget cell) =>
        PackedCell.Terrain(cell.InitialCell) == 1 &&
        PackedCell.Fuel(cell.InitialCell) > 0 &&
        PackedCell.Flammability(cell.InitialCell) > 0 &&
        BurnableMaterials.Contains(cell.MaterialClass);

    private static FieldTarget? FirstInGrid(IEnumerable<FieldTarget> candidates) =>
        Best(candidates, static cell => cell.CellIndex);

    private static FieldTarget? MostContaminated(IEnumerable<FieldTarget> candidates) =>
        Best(candidates, static cell => (-cell.SoilContamination, -PackedCell.Fuel(cell.InitialCell), cell.CellIndex));

    private static FieldTarget? NearestCenter(IEnumerable<FieldTarget> candidates, FireGrid grid)
    {
        float x = (grid.Width - 1) / 2f;
        float y = (grid.Height - 1) / 2f;
        float z = (grid.Depth - 1) / 2f;
        return Best(candidates, cell =>
        {
            float dx = cell.X - x;
            float dy = cell.Y - y;
            float dz = cell.Z - z;
            return (dx * dx + dy * dy + dz * dz, cell.CellIndex);
        });
    }

    // Single-cell commands only need the lowest rank. Keep the first exact
    // tie, as a stable sort would, without buffering the whole import.
    private static FieldTarget? Best<TRank>(IEnumerable<FieldTarget> candidates, Func<FieldTarget, TRank> rank)
        where TRank : IComparable<TRank>
    {
        (FieldTarget Cell, TRank Rank)? best = null;
        foreach (var cell in candidates)
        {
            var score = rank(cell);
            if (best is null || score.CompareTo(best.Value.Rank) < 0)
                best = (cell, score);
        }

        return best?.Cell;
    }
}
