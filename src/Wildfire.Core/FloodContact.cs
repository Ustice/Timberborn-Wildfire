namespace Wildfire.Core;

/// <summary>Direct liquid contact restores the same wetness band as standing water
/// at world formation. Heat and evaporation still run in the ordinary fire step.</summary>
public static class FloodContact
{
    public const byte Saturated = 3;

    public static FireSimChange? WetFuel(int index, ushort cell)
    {
        if (PackedCell.Terrain(cell) == 0 || PackedCell.Fuel(cell) == 0 || PackedCell.Water(cell) >= Saturated)
            return null;
        return new FireSimChange(index, SetWater: Saturated);
    }
}
