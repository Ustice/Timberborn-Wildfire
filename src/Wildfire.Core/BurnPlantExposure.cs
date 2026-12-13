namespace Wildfire.Core;

public enum BurnPlantKind { Crop, Tree }
public readonly record struct BurnPlant(int Root, BurnPlantKind Kind);
public readonly record struct BurnExposure(int Nearby, int Downwind);

/// <summary>Local plant census in map space. Ash can fall to a different layer.
/// The radius limits the search, not the distance pollutants can travel.</summary>
public readonly record struct BurnPlantExposure(BurnExposure Crops, BurnExposure Trees)
{
    public const int Radius = 10;

    internal static BurnPlantExposure Measure(FireGrid grid, FireSimWind wind,
        HashSet<(int X, int Y)> sources, IEnumerable<BurnPlant> plants)
    {
        BurnExposure crops = default, trees = default;
        foreach (var plant in plants.Distinct())
        {
            var (x, y, _) = grid.FromIndex(plant.Root);
            var (nearby, downwind) = Check(x, y);
            if (!nearby) continue;
            ref var group = ref (plant.Kind == BurnPlantKind.Tree ? ref trees : ref crops);
            group = new(group.Nearby + 1, group.Downwind + (downwind ? 1 : 0));
        }
        return new(crops, trees);

        (bool Nearby, bool Downwind) Check(int x, int y)
        {
            bool close = false;
            // Bound the work per plant even if an entire forest was selected.
            for (int dy = -Radius; dy <= Radius; dy++)
            for (int dx = -Radius; dx <= Radius; dx++)
            {
                if (dx * dx + dy * dy > Radius * Radius || !sources.Contains((x - dx, y - dy))) continue;
                close = true;
                if (wind.DirectionX * dx + wind.DirectionY * dy > 0)
                    return (true, true);
            }
            return (close, false);
        }
    }
}
