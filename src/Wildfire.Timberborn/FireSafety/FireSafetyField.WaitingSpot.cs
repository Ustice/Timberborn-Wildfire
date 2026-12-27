using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Beavers;

namespace Wildfire.Timberborn.FireSafety;

public sealed partial class FireSafetyField
{
    // When work is blocked, look for a short move on this side of the hazard.
    internal Vector3? WaitingSpot(Vector3 position, Vector3? exit)
    {
        if (!TryObserve(out var field)) return null;
        bool Reachable(Vector3 to) => OnMesh(to) &&
            Distance(Hazards(field), position, to, escaping: true, out _) is <= 2.5;
        return FindWaitingSpot(field, position, exit, Reachable);
    }

    internal static Vector3? FindWaitingSpot(FireFieldObservation field, Vector3 position, Vector3? exit,
        Func<Vector3, bool> reachable)
    {
        var hazards = Hazards(field);
        int risk = hazards.Risk(Point(position));
        // A worker inside another building can be standing in fire even
        // when its entrance is clear. Let native walking handle the exit.
        if (exit is { } door)
            return risk >= 2 && hazards.Risk(Point(door)) is >= 0 and < 2 ? door : null;

        // A walkable tile can still expose the resident to smoke next door.
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        bool ClearAir(Vector3 p) =>
            BeaverNeighborhood.Breathable(grid, field.TransportFields, (int)p.x, (int)p.z, (int)p.y);
        if (risk < 0 || (risk < 2 && ClearAir(position))) return null;
        var center = new Vector3((int)position.x + .5f, (int)position.y, (int)position.z + .5f);
        foreach (var offset in RetreatOffsets)
        {
            var target = center + offset;
            if (hazards.Risk(Point(target)) is >= 0 and < 2 && ClearAir(target) && reachable(target))
                return target;
        }
        return null;
    }
}
