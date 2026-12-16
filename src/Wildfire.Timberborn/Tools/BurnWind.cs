using Timberborn.Localization;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tools;

internal readonly record struct BurnWind(string DirectionKey, int Percent)
{
    // Only the description rotates. Counts and orders stay in grid space.
    internal static BurnWind InView(FireSimWind wind)
    {
        if (wind.Strength == 0f) return new("Wildfire.Burn.NoWind", 0);
        var camera = UnityEngine.Camera.main;
        var view = camera
            ? camera.transform.InverseTransformDirection(wind.DirectionX, 0f, wind.DirectionY)
            : default;
        return new(Label(view.x, view.y), (int)Math.Round(wind.Strength * 100));
    }

    internal string Describe(ILoc loc) =>
        DirectionKey == "Wildfire.Burn.NoWind" ? loc.T(DirectionKey) : loc.T(DirectionKey, Percent);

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
