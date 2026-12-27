namespace Wildfire.Core;

// Work is measured in fractions of the recipe's fuel unit. Keep fractional
// progress across shifts. A blocked outlet cannot bank full past emissions.
public static class Exhaust
{
    private const int PulsesPerFuel = 32;
    private const byte Strength = 4;

    public static float Accumulate(float work, float recipeProgress, int cyclesPerFuel) =>
        work + recipeProgress * PulsesPerFuel / cyclesPerFuel;

    internal static FireSimChange? Emit(int index, ushort cell, WildfireTransportFieldState air)
    {
        // Never replace a hotter cell, an occupied vent or another grade.
        if (PackedCell.Terrain(cell) != 0 || PackedCell.Fuel(cell) != 0 || PackedCell.Water(cell) != 0 ||
            PackedCell.BurningLevel(cell) != 0 || air.SmokeContamination != 0) return null;
        if (PackedCell.Heat(cell) >= Strength && air.Smoke >= Strength) return null;
        return new(index, SetHeat: PackedCell.Heat(cell) < Strength ? Strength : null,
            SetSmoke: air.Smoke < Strength ? Strength : null);
    }
}
