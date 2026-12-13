namespace Wildfire.Core;

/// <summary>Peak heat in a five-cell cube around a sensor. No fuel or flame requirement.</summary>
public static class LocalHeat
{
    public const int Radius = 2;
    public const int Maximum = 15;

    public static int Peak(FireGrid grid, IReadOnlyList<ushort> cells, int x, int y, int z)
    {
        if (cells.Count != grid.CellCount) throw new ArgumentException("Incomplete heat field.", nameof(cells));
        int peak = 0;
        for (int k = Math.Max(z - Radius, 0); k <= Math.Min(z + Radius, grid.Depth - 1); k++)
        for (int j = Math.Max(y - Radius, 0); j <= Math.Min(y + Radius, grid.Height - 1); j++)
        for (int i = Math.Max(x - Radius, 0); i <= Math.Min(x + Radius, grid.Width - 1); i++)
        {
            peak = Math.Max(peak, PackedCell.Heat(cells[grid.ToIndex(i, j, k)]));
            if (peak == Maximum) return peak;
        }
        return peak;
    }
}
