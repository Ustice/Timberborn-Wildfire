using System.Reflection;
using Timberborn.Planting;
using Timberborn.WorkSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Compatibility;

// The native finder is internal. Bind its two methods once per workplace. If the
// game changes them, ordinary planting and visits to growing plants still work.
internal sealed record NativePlanting(Func<Vector3, PlantingSpot?> Next, Func<PlantingSpot, PlantableSpec?, bool> Valid)
{
    internal static NativePlanting? For(Workplace workplace)
    {
        foreach (var component in workplace.AllComponents)
            if (component.GetType().FullName == "Timberborn.Planting.PlantingSpotFinder")
                return Bind(component);
        return null;
    }

    internal static NativePlanting? Bind(object finder)
    {
        var type = finder.GetType();
        var next = type.GetMethod("FindClosest", new[] { typeof(Vector3) });
        var valid = type.GetMethod("CanPlantAt", BindingFlags.NonPublic | BindingFlags.Instance,
            null, new[] { typeof(PlantingSpot), typeof(PlantableSpec) }, null);
        if (next?.ReturnType != typeof(PlantingSpot?) || valid?.ReturnType != typeof(bool)) return null;
        return new((Func<Vector3, PlantingSpot?>)next.CreateDelegate(typeof(Func<Vector3, PlantingSpot?>), finder),
            (Func<PlantingSpot, PlantableSpec?, bool>)valid.CreateDelegate(typeof(Func<PlantingSpot, PlantableSpec?, bool>), finder));
    }
}
