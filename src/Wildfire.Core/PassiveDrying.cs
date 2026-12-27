namespace Wildfire.Core;

/// <summary>Moisture exchange in cold fuel between fires. The ordinary solver handles heat evaporation.</summary>
public static class PassiveDrying
{
    // At stock cadence, each site gains or loses at most one wetness band per 48 game seconds.
    // Distribute checks across ticks and resume from the existing saved fire clock.
    public const int Interval = 48;
    public static int FirstCell(uint completedTick) => FirstCell(completedTick, 1);

    // Consecutive one-second groups share one cold-fuel observation on a slower
    // step. Require exact alignment so no group straddles an interval boundary.
    public static int FirstCell(uint completedTick, int secondsPerStep)
    {
        if (secondsPerStep <= 0 || Interval % secondsPerStep != 0)
            throw new ArgumentOutOfRangeException(nameof(secondsPerStep));
        return (int)(completedTick % (Interval / secondsPerStep)) * secondsPerStep;
    }

    public static FireSimChange? DryFuel(int index, ushort cell, byte ambient) =>
        Exchange(index, cell, ambient, WildfireMaterialClass.Empty);

    // The soil band is local to this cell. It limits drying for all fuel,
    // but only plant material in contact with soil can gain a band from it.
    public static FireSimChange? Exchange(int index, ushort cell, byte soil, WildfireMaterialClass material)
    {
        int water = PackedCell.Water(cell);
        if (water == soil || PackedCell.Fuel(cell) == 0 || PackedCell.Terrain(cell) == 0 ||
            PackedCell.Heat(cell) > 0 || PackedCell.BurningLevel(cell) > 0)
            return null;
        if (water > soil) return new FireSimChange(index, SetWater: (byte)(water - 1));
        if (water == FloodContact.Saturated || material is not
            (WildfireMaterialClass.Vegetation or WildfireMaterialClass.Crop or WildfireMaterialClass.Tree or WildfireMaterialClass.Brush))
            return null;
        return new FireSimChange(index, SetWater: (byte)(water + 1));
    }
}
