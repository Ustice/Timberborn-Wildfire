using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Beavers;

namespace Wildfire.Timberborn.FireSafety;

public sealed partial class FireSafetyField
{
    internal bool CanWait(Vector3 position) => TryObserve(out var field) && CanWait(field, position);

    internal static bool CanWait(FireFieldObservation field, Vector3 position) =>
        Hazards(field).Risk(Point(position)) is >= 0 and < 2 && ClearAir(field, position);

    // A walkable tile can still expose a stationary beaver to smoke next door.
    private static bool ClearAir(FireFieldObservation field, Vector3 position) =>
        BeaverNeighborhood.Breathable(new FireGrid(field.Width, field.Height, field.Depth),
            field.TransportFields, (int)position.x, (int)position.z, (int)position.y);

    // When work is blocked, look for a short move on this side of the hazard.
    internal Vector3? WaitingSpot(Vector3 position, Vector3? exit) =>
        TryObserve(out var field) ? WaitingSpot(field, position, exit) : null;

    private Vector3? WaitingSpot(FireFieldObservation field, Vector3 position, Vector3? exit)
    {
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

        if (risk < 0 || (risk < 2 && ClearAir(field, position))) return null;
        var center = new Vector3((int)position.x + .5f, (int)position.y, (int)position.z + .5f);
        foreach (var offset in RetreatOffsets)
        {
            var target = center + offset;
            if (CanWait(field, target) && reachable(target))
                return target;
        }
        return null;
    }
}
