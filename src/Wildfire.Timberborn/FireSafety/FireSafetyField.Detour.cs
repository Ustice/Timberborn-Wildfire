using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

internal readonly record struct DeliveryDetour(Vector3 First, Vector3? Second);

// A loaded worker keeps the final job destination. Bends belong to this
// walk only, so restoring an order never assumes yesterday's air is safe.
internal readonly record struct DeliveryRoute(long Revision, Vector3 End, DeliveryDetour? Via)
{
    internal Vector3 Current => Via?.First ?? End;
    internal DeliveryRoute Next() => Via is { } bend
        ? this with { Via = bend.Second is { } next ? new DeliveryDetour(next, null) : null }
        : throw new InvalidOperationException("Already on the final approach.");
}

public sealed partial class FireSafetyField
{
    private readonly record struct Blockage(WalkPoint Center, Vector3 Direction);

    // Unimplemented partial methods are erased outside the private crop probe.
    partial void StartPlan();
    partial void CountPathQuery();
    partial void EndPlan(bool found, DeliveryDetour? detour);

    internal bool TryPlanDelivery(Vector3 start, Vector3 end, out DeliveryRoute route)
    {
        long revision = Revision;
        bool found = TryDelivery(start, end, out var via);
        route = new(revision, end, via);
        return found && Revision == revision;
    }

    // Prefer a direct escape. Try one bounded bypass back to the station
    // from a safe tile before handing off to local retreat.
    internal bool TryWardenReturn(Vector3 start, IEnumerable<Vector3> accesses, out DeliveryRoute route)
    {
        Vector3? first = null;
        foreach (var access in accesses)
        {
            if (SafeRoute(start, access, escaping: true))
            {
                route = new(Revision, access, null);
                return true;
            }
            first ??= access;
        }
        if (first is { } station && SafePosition(start) && TryPlanDelivery(start, station, out route))
            return true;
        bool found = TryRetreat(start, Array.Empty<Vector3>(), out var safe);
        route = new(Revision, safe, null);
        return found;
    }

    // Only a committed trip gets this extra search. Never run it for every
    // possible job, water source or responder target in the district.
    internal bool TryDelivery(Vector3 start, Vector3 end, out DeliveryDetour? detour)
    {
        detour = null;
        if (!TryObserve(out var field)) return false;
        StartPlan();
        bool found = PlanDelivery(field, start, end, out detour);
        EndPlan(found, detour);
        return found;
    }

    private bool PlanDelivery(FireFieldObservation field, Vector3 start, Vector3 end, out DeliveryDetour? detour)
    {
        detour = null;
        var hazards = Hazards(field);
        bool Usable(Vector3 p) => hazards.Risk(Point(p)) is >= 0 and < 2 && _navigation.IsOnNavMesh(p);
        if (Distance(hazards, start, end, false, out var blocked).HasValue) return true;
        if (blocked is not { } hit) return false;

        // A loaded worker can already be beside the dangerous cell after a
        // reload. Try continuing down the same side before searching both sides.
        var center = new Vector3((float)hit.Center.X, (float)hit.Center.Z, (float)hit.Center.Y);
        var dx = Mathf.Floor(start.x) + .5f - center.x;
        var dz = Mathf.Floor(start.z) + .5f - center.z;
        if (start.y == center.y && Math.Abs(dx) + Math.Abs(dz) == 1)
        {
            var bend = center + new Vector3(dx == 0 ? 2 * Math.Sign(end.x - center.x) : dx,
                0, dz == 0 ? 2 * Math.Sign(end.z - center.z) : dz);
            if (Usable(bend) && !_navigation.InStoppingProximity(start, bend) &&
                Distance(hazards, start, bend, false, out _).HasValue &&
                Distance(hazards, bend, end, false, out _).HasValue)
            {
                detour = new DeliveryDetour(bend, null);
                return true;
            }
        }

        var direction = hit.Direction;
        if (direction.y != 0 || direction.x == 0 && direction.z == 0) return false;
        var forward = direction.normalized;
        var lateral = Vector3.Cross(Vector3.up, forward);
        double best = double.PositiveInfinity;
        foreach (int offset in LateralOffsets)
        {
            var side = center + lateral * offset;
            var entry = CellCenter(side - forward * 2);
            var exit = CellCenter(side + forward * 2);
            if (!Usable(entry) || !Usable(exit)) continue;
            if (Distance(hazards, start, entry, false, out _) is not double a ||
                Distance(hazards, entry, exit, false, out _) is not double b ||
                Distance(hazards, exit, end, false, out _) is not double c || a + b + c >= best) continue;
            best = a + b + c;
            detour = new DeliveryDetour(entry, exit);
        }
        return detour.HasValue;
    }

    private static readonly int[] LateralOffsets = { 1, -1, 2, -2, 3, -3 };

    private static Vector3 CellCenter(Vector3 p) =>
        new(Mathf.Floor(p.x) + .5f, p.y, Mathf.Floor(p.z) + .5f);
}
