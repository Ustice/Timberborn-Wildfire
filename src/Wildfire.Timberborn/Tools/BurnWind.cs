namespace Wildfire.Timberborn.Tools;

internal static class BurnWind
{
    internal static string Label(float right, float up)
    {
        if (right * right + up * up < 0.0001f) return "Wildfire.Burn.Wind";
        int octant = (int)Math.Round(Math.Atan2(up, right) * 4 / Math.PI);
        return octant switch
        {
            0 => "Wildfire.Burn.WindRight",
            1 => "Wildfire.Burn.WindUpperRight",
            2 => "Wildfire.Burn.WindUp",
            3 => "Wildfire.Burn.WindUpperLeft",
            -3 => "Wildfire.Burn.WindLowerLeft",
            -2 => "Wildfire.Burn.WindDown",
            -1 => "Wildfire.Burn.WindLowerRight",
            _ => "Wildfire.Burn.WindLeft"
        };
    }
}
