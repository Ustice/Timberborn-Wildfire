namespace Wildfire.Core;

/// <summary>Measurements within two cells of an instrument along each axis.</summary>
public static class LocalReadings
{
    public const int Radius = 2;
    public const int MaximumHeat = 15;
    public const int MaximumFlame = 7;
    public const int MaximumSmoke = 7;

    public static int PeakHeat(FireGrid grid, IReadOnlyList<ushort> cells, int x, int y, int z) =>
        HeatPeaks(grid, cells, x, y, z, static (_, _, _) => false).IncludingGround;

    public static (int Exposed, int IncludingGround) HeatPeaks(FireGrid grid, IReadOnlyList<ushort> cells,
        int x, int y, int z, Func<int, int, int, bool> buried)
    {
        var peaks = ThermalPeaks(grid, cells, x, y, z, buried);
        return (peaks.Exposed, peaks.IncludingGround);
    }

    // In a cutaway the player can hide layers. The sensor always samples the
    // whole box. Heat and active fire can peak in different cells.
    public static (int Exposed, int IncludingGround, int Flame) ThermalPeaks(FireGrid grid, IReadOnlyList<ushort> cells,
        int x, int y, int z, Func<int, int, int, bool> buried)
    {
        if (cells.Count != grid.CellCount) throw new ArgumentException("Incomplete heat field.", nameof(cells));
        int peak = 0, exposed = 0, flame = 0;
        var box = Bounds(grid, x, y, z);
        for (int k = box.LowZ; k <= box.HighZ; k++)
        for (int j = box.LowY; j <= box.HighY; j++)
        for (int i = box.LowX; i <= box.HighX; i++)
        {
            ushort cell = cells[grid.ToIndex(i, j, k)];
            if (PackedCell.HasBurningFuel(cell)) flame = Math.Max(flame, PackedCell.BurningLevel(cell));
            int heat = PackedCell.Heat(cell);
            peak = Math.Max(peak, heat);
            if (heat > exposed && !buried(i, j, k)) exposed = heat;
            if (exposed == MaximumHeat && flame == MaximumFlame) return (exposed, peak, flame);
        }
        return (exposed, peak, flame);
    }

    // The thickest smoke and the most contaminated smoke can be in different cells.
    public static (int Smoke, int Contamination) AirQuality(FireGrid grid, IReadOnlyList<uint> transport,
        int x, int y, int z)
    {
        if (transport.Count != grid.CellCount) throw new ArgumentException("Incomplete air field.", nameof(transport));
        int smoke = 0, contamination = 0;
        var box = Bounds(grid, x, y, z);
        for (int k = box.LowZ; k <= box.HighZ; k++)
        for (int j = box.LowY; j <= box.HighY; j++)
        for (int i = box.LowX; i <= box.HighX; i++)
        {
            WildfireTransportFieldState.ReadSmoke(transport[grid.ToIndex(i, j, k)], out byte density, out byte grade);
            smoke = Math.Max(smoke, density);
            contamination = Math.Max(contamination, grade);
            if (smoke == MaximumSmoke && contamination == MaximumSmoke) return (smoke, contamination);
        }
        return (smoke, contamination);
    }

    public static (int LowX, int HighX, int LowY, int HighY, int LowZ, int HighZ)
        Bounds(FireGrid grid, int x, int y, int z) =>
        (Math.Max(x - Radius, 0), Math.Min(x + Radius, grid.Width - 1),
         Math.Max(y - Radius, 0), Math.Min(y + Radius, grid.Height - 1),
         Math.Max(z - Radius, 0), Math.Min(z + Radius, grid.Depth - 1));
}
