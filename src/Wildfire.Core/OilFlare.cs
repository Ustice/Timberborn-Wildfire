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
        byte side = (byte)Math.Min(Units, 2);
        yield return new(Cell, AddHeat: (byte)(2 + 2 * side));
        if (z + 1 < grid.Depth) yield return new(Cell + layer, AddHeat: (byte)(1 + 2 * side));
        if (x > 0) yield return new(Cell - 1, AddHeat: side);
        if (x + 1 < grid.Width) yield return new(Cell + 1, AddHeat: side);
        if (y > 0) yield return new(Cell - grid.Width, AddHeat: side);
        if (y + 1 < grid.Height) yield return new(Cell + grid.Width, AddHeat: side);
    }
}
