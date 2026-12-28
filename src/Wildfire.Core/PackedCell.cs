namespace Wildfire.Core;

public static class PackedCell
{
    private const ushort FuelMask = 0b0000_0000_0000_1111;
    internal const ushort HeatMask = 0b0000_0000_1111_0000;
    private const ushort FlammabilityMask = 0b0000_0011_0000_0000;
    private const ushort WaterMask = 0b0000_1100_0000_0000;
    private const ushort TerrainMask = 0b0001_0000_0000_0000;
    private const ushort BurningLevelMask = 0b1110_0000_0000_0000;

    internal const ushort ThermalMask = HeatMask | BurningLevelMask;

    public static ushort Pack(int fuel, int heat, int flammability, int water, int terrain, int burningLevel)
    {
        return (ushort)(
            ((fuel & 0b1111) << 0) |
            ((heat & 0b1111) << 4) |
            ((flammability & 0b11) << 8) |
            ((water & 0b11) << 10) |
            ((terrain & 0b1) << 12) |
            ((burningLevel & 0b111) << 13));
    }

    public static int Fuel(ushort cell) => (cell >> 0) & 0b1111;

    public static int Heat(ushort cell) => (cell >> 4) & 0b1111;

    public static int Flammability(ushort cell) => (cell >> 8) & 0b11;

    public static int Water(ushort cell) => (cell >> 10) & 0b11;

    public static int Terrain(ushort cell) => (cell >> 12) & 0b1;

    public static int BurningLevel(ushort cell) => (cell >> 13) & 0b111;

    public static bool HasBurningFuel(ushort cell) => (cell & BurningLevelMask) != 0 && (cell & FuelMask) != 0;

    // Even a spent flame with no remaining fuel requires a simulation step.
    internal static bool HasHeatOrFlame(ReadOnlySpan<ushort> cells)
    {
        var words = System.Runtime.InteropServices.MemoryMarshal.Cast<ushort, ulong>(cells);
        if (PackedFieldScan.Find(words, 0, ThermalMask * PackedFieldScan.FourCells) < words.Length) return true;
        for (int i = words.Length * 4; i < cells.Length; i++)
            if ((cells[i] & ThermalMask) != 0) return true;
        return false;
    }

    /// <summary>Next flame with fuel in grid order, or -1 when none remain.</summary>
    public static int FindBurningFuel(IReadOnlyList<ushort> cells, int start = 0)
    {
        if (start < 0) throw new ArgumentOutOfRangeException(nameof(start));
        if (cells is PublishedPages<ushort> pages)
        {
            if (pages.FromStationarySnapshot) return -1;
            while (start < pages.Count)
            {
                var page = pages.NextPage(ref start, pages.Count, BurningLevelMask * PackedFieldScan.FourCells);
                int match = FindInPlane(page, 0);
                if (match >= 0) return start + match;
                start += page.Length;
            }
            return -1;
        }
        if (cells is PublishedPlane<ushort> view)
            return view.FromStationarySnapshot ? -1 : FindInPlane(view.Span, start);
        if (cells is ushort[] array) return FindInPlane(array, start);
        for (int i = start; i < cells.Count; i++)
            if (HasBurningFuel(cells[i])) return i;
        return -1;
    }

    // Check nearby flames directly before switching to the block search.
    // Check each candidate separately so a spent flame cannot use adjacent fuel.
    private static int FindInPlane(ReadOnlySpan<ushort> cells, int start)
    {
        if (start >= cells.Length) return -1;
        int stop = start + Math.Min(8, cells.Length - start);
        for (; start < stop; start++)
            if (HasBurningFuel(cells[start])) return start;
        const ulong flames = BurningLevelMask * PackedFieldScan.FourCells;
        var groups = System.Runtime.InteropServices.MemoryMarshal.Cast<ushort, ulong>(cells);
        for (int group = start / 4; group < groups.Length; group++)
        {
            group = PackedFieldScan.Find(groups, group, flames);
            if (group == groups.Length) break;
            int offset = group * 4;
            for (int i = Math.Max(offset, start); i < offset + 4; i++)
                if (HasBurningFuel(cells[i])) return i;
        }
        for (int i = Math.Max(groups.Length * 4, start); i < cells.Length; i++)
            if (HasBurningFuel(cells[i])) return i;
        return -1;
    }

    public static ushort SetFuel(ushort cell, int fuel)
    {
        return (ushort)((cell & ~FuelMask) | ((fuel & 0b1111) << 0));
    }

    public static ushort SetHeat(ushort cell, int heat)
    {
        return (ushort)((cell & ~HeatMask) | ((heat & 0b1111) << 4));
    }

    public static ushort SetFlammability(ushort cell, int flammability)
    {
        return (ushort)((cell & ~FlammabilityMask) | ((flammability & 0b11) << 8));
    }

    public static ushort SetWater(ushort cell, int water)
    {
        return (ushort)((cell & ~WaterMask) | ((water & 0b11) << 10));
    }

    public static ushort SetTerrain(ushort cell, int terrain)
    {
        return (ushort)((cell & ~TerrainMask) | ((terrain & 0b1) << 12));
    }

    public static ushort SetBurningLevel(ushort cell, int burningLevel)
    {
        return (ushort)((cell & ~BurningLevelMask) | ((burningLevel & 0b111) << 13));
    }
}
