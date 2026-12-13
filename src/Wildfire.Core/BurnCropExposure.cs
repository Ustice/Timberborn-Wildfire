namespace Wildfire.Core;

/// <summary>Local crop census in map space. Ash can fall to a different layer.
/// The radius limits the search, not the distance pollutants can travel.</summary>
public readonly record struct BurnCropExposure(int Nearby, int Downwind)
{
    public const int Radius = 10;

    internal static BurnCropExposure Measure(FireGrid grid, FireSimWind wind,
        HashSet<(int X, int Y)> sources, IEnumerable<int> liveCrops)
    {
        int nearby = 0, downwind = 0;
        foreach (int root in liveCrops.Distinct())
        {
            var (x, y, _) = grid.FromIndex(root);
            var exposure = Check(x, y);
            if (exposure.Nearby) nearby++;
            if (exposure.Downwind) downwind++;
        }
        return new(nearby, downwind);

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
