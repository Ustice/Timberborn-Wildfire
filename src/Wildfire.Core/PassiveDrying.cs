namespace Wildfire.Core;

/// <summary>Weathering of cold damp fuel between fires. The ordinary solver handles heat evaporation.</summary>
public static class PassiveDrying
{
    // At stock cadence, each site loses at most one wetness band per 48 game seconds.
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

    public static FireSimChange? DryFuel(int index, ushort cell, byte ambient)
    {
        int water = PackedCell.Water(cell);
        if (water <= ambient || PackedCell.Fuel(cell) == 0 || PackedCell.Terrain(cell) == 0 ||
            PackedCell.Heat(cell) > 0 || PackedCell.BurningLevel(cell) > 0)
            return null;
        return new FireSimChange(index, SetWater: (byte)(water - 1));
    }
}
