namespace Wildfire.Core;

/// <summary>A single tank can lose several units across its footprint in a step.
/// The plume rises above the first loss and warms the four touching cells.
/// Normal transport, wetness and fuel determine whether anything catches.</summary>
public readonly record struct OilFlare(int Cell, int Units)
{
    public IEnumerable<FireSimChange> Heat(FireGrid grid)
    {
        if (Units <= 0) yield break;
        var (x, y, z) = grid.FromIndex(Cell);
        int layer = grid.Width * grid.Height;
        // Additional losses strengthen the vertical plume. Keep the horizontal
        // impulse small even when an entire tank wall burns at once.
        byte plume = (byte)Math.Min(Units, 2);
        yield return new(Cell, AddHeat: (byte)(1 + plume));
        if (z + 1 < grid.Depth) yield return new(Cell + layer, AddHeat: plume);
        if (x > 0) yield return new(Cell - 1, AddHeat: 1);
        if (x + 1 < grid.Width) yield return new(Cell + 1, AddHeat: 1);
        if (y > 0) yield return new(Cell - grid.Width, AddHeat: 1);
        if (y + 1 < grid.Height) yield return new(Cell + grid.Width, AddHeat: 1);
    }
}
