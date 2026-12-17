namespace Wildfire.Core;

/// <summary>Depth of water in this cell determines how quickly it wets the fuel.
/// The solver still handles evaporation, heating and ignition.</summary>
public static class FloodContact
{
    public const byte Saturated = 3;

    // The residual film at the front of a wave cannot quench a fire on its own.
    // Allow for float rounding when subtracting whole submerged layers.
    public static byte Uptake(double overlap) => (overlap + 1e-6) switch
    {
        >= .10 => Saturated,
        >= .05 => 2,
        >= .01 => 1,
        _ => 0
    };

    public static FireSimChange? WetFuel(int index, ushort cell, byte uptake, ReadOnlySpan<FireSimChange> pending)
    {
        if (uptake == 0 || PackedCell.Terrain(cell) == 0 || PackedCell.Fuel(cell) == 0) return null;
        // A queued bucket or absolute edit can change the water before contact.
        // Otherwise use an absolute amount so cold fields can avoid a full step.
        foreach (var edit in pending)
            if (edit.CellIndex == index && (edit.SetWater.HasValue || edit.AddWater.HasValue || edit.SetCell.HasValue))
                return new FireSimChange(index, AddWater: uptake);
        int water = PackedCell.Water(cell);
        if (water == Saturated) return null;
        return new FireSimChange(index, SetWater: (byte)Math.Min(Saturated, water + uptake));
    }
}
