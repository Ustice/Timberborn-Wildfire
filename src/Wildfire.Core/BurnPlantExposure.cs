namespace Wildfire.Core;

public enum BurnPlantKind { Crop, Tree }
public readonly record struct BurnPlant(int Root, BurnPlantKind Kind);
public readonly record struct BurnExposure(int Nearby, int Downwind);

/// <summary>Local plant census in map space. Ash can fall to a different layer.
/// The radius limits the search, not the distance pollutants can travel.</summary>
public readonly record struct BurnPlantExposure(BurnExposure Crops, BurnExposure Trees)
{
    public const int Radius = 10;
}

// One burn review only. A trunk and its crown share a source column,
// but crops planted at different heights are separate plants.
internal sealed class BurnPlantSurvey
{
    private readonly FireGrid _grid;
    private readonly bool[]?[] _rows;

    internal BurnPlantSurvey(FireGrid grid)
    {
        _grid = grid;
        _rows = new bool[grid.Height][];
    }

    internal void AddSource(int cell)
    {
        var (x, y, _) = _grid.FromIndex(cell);
        var row = _rows[y] ??= new bool[_grid.Width];
        row[x] = true;
    }

    internal BurnPlantExposure Measure(FireSimWind wind, IEnumerable<BurnPlant> plants)
    {
        BurnExposure crops = default, trees = default;
        var counted = new HashSet<BurnPlant>();
        foreach (var plant in plants)
        {
            var (x, y, _) = _grid.FromIndex(plant.Root);
            var (nearby, downwind) = Check(x, y, wind);
            if (!nearby || !counted.Add(plant)) continue;
            ref var group = ref (plant.Kind == BurnPlantKind.Tree ? ref trees : ref crops);
            group = new(group.Nearby + 1, group.Downwind + (downwind ? 1 : 0));
        }
        return new(crops, trees);
    }

    private (bool Nearby, bool Downwind) Check(int x, int y, FireSimWind wind)
    {
        const int radius = BurnPlantExposure.Radius;
        int left = Math.Max(0, x - radius), right = Math.Min(_grid.Width - 1, x + radius);
        int bottom = Math.Max(0, y - radius), top = Math.Min(_grid.Height - 1, y + radius);
        bool nearby = false;
        for (int row = bottom; row <= top; row++)
        {
            if (_rows[row] is not { } sources) continue;
            for (int column = left; column <= right; column++)
            {
                if (!sources[column]) continue;
                int dx = x - column, dy = y - row;
                if (dx * dx + dy * dy > radius * radius) continue;
                nearby = true;
                if (wind.DirectionX * dx + wind.DirectionY * dy > 0) return (true, true);
            }
        }
        return (nearby, false);
    }
}
