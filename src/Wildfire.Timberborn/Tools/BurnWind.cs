using Timberborn.Localization;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tools;

internal readonly record struct BurnWind(int? Octant, int Percent)
{
    // Only the description rotates. Counts and orders stay in grid space.
    internal static BurnWind InView(FireSimWind wind)
    {
        if (wind.Strength == 0f) return default;
        var camera = UnityEngine.Camera.main;
        var view = camera
            ? camera.transform.InverseTransformDirection(wind.DirectionX, 0f, wind.DirectionY)
            : default;
        return Project(view.x, view.y, wind.Strength);
    }

    internal static BurnWind Project(float right, float up, float strength)
    {
        if (strength <= 0) return default;
        int? octant = right * right + up * up < 0.0001f
            ? null : (int)Math.Round(Math.Atan2(up, right) * 4 / Math.PI);
        return new(octant, Math.Max(1, (int)Math.Round(strength * 100)));
    }

    internal string Describe(ILoc loc) => Percent == 0 ? loc.T(DirectionKey) : loc.T(DirectionKey, Percent);

    internal string DirectionKey => Octant switch
    {
        null => Percent == 0 ? "Wildfire.Burn.NoWind" : "Wildfire.Burn.Wind",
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
