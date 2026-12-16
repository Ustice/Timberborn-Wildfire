using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

internal readonly record struct DeliveryDetour(Vector3 First, Vector3? Second)
{
    internal DeliveryDetour? Next => Second is { } next ? new DeliveryDetour(next, null) : null;
}

// Keep intermediate stops separate from the actual job destination.
// A saved bend must pass today's route checks before the worker uses it.
internal readonly record struct DeliveryRoute(long Revision, Vector3 End, DeliveryDetour? Via)
{
    internal Vector3 Current => Via?.First ?? End;
    internal bool IsFinalAccess(IEnumerable<Vector3> entrances) => !Via.HasValue && entrances.Contains(End);
    internal DeliveryRoute Next() => Via is { } bend
        ? this with { Via = bend.Next }
        : throw new InvalidOperationException("Already on the final approach.");
}

public sealed partial class FireSafetyField
{
    internal readonly record struct Blockage(WalkPoint Center, Vector3 Direction);

    // Unimplemented partial methods are erased outside private route trials.
    partial void StartPlan();
    partial void CountPathQuery();
    partial void EndPlan(bool found, DeliveryDetour? detour);

    // Use this for one destination, never for every possible job, water
    // source or responder target in the district.
    internal bool TryPlanDelivery(Vector3 start, Vector3 end, out DeliveryRoute route)
    {
        route = default;
        long revision = Revision;
        if (!TryObserve(out var field)) return false;
        StartPlan();
        bool found = PlanDelivery(field, start, end, out var via) && Revision == revision;
        EndPlan(found, via);
        if (found) route = new(revision, end, via);
        return found;
    }

    // Only the already chosen destination gets a bypass. A safe retreat
    // elsewhere cannot stand in for reaching a reserved inventory.
    internal bool TryPlanReturn(Vector3 start, IEnumerable<Vector3> accesses, out DeliveryRoute route)
    {
        route = default;
        long revision = Revision;
        if (!TryObserve(out var field)) return false;
        var plan = PlanReturn(field, start, accesses, revision);
        if (!plan.HasValue || Revision != revision) return false;
        route = plan.Value;
        return true;
    }

    private DeliveryRoute? PlanReturn(FireFieldObservation field, Vector3 start,
        IEnumerable<Vector3> accesses, long revision)
    {
        var hazards = Hazards(field);
        (Vector3 End, Blockage Hit)? blocked = null;
        foreach (var access in accesses)
        {
            if (Distance(hazards, start, access, true, out var hit).HasValue)
                return new(revision, access, null);
            if (hit.HasValue) blocked ??= (access, hit.Value);
        }
        if (blocked is not { } first || hazards.Risk(Point(start)) is < 0 or >= 2) return null;
        return Bypass(hazards, start, first.End, first.Hit, revision);
    }

    // Use the obstruction the pathfinder actually hit. Repeating its query
    // can produce a different route across an equally short stretch of land.
    internal DeliveryRoute? Bypass(FireFieldObservation field, Vector3 start, Vector3 end, Blockage hit)
    {
        long revision = Revision;
        var route = Bypass(Hazards(field), start, end, hit, revision);
        return revision == Revision ? route : null;
    }

    private DeliveryRoute? Bypass(WalkHazards hazards, Vector3 start, Vector3 end, Blockage hit, long revision)
    {
        StartPlan();
        bool found = PlanBypass(hazards, start, end, hit, out var via);
        EndPlan(found, via);
        return found ? new(revision, end, via) : null;
    }

    internal bool TryWardenReturn(Vector3 start, IEnumerable<Vector3> accesses, out DeliveryRoute route)
    {
        if (TryPlanReturn(start, accesses, out route)) return true;
        bool found = TryRetreat(start, Array.Empty<Vector3>(), out var safe);
        route = new(Revision, safe, null);
        return found;
    }

    private bool PlanDelivery(FireFieldObservation field, Vector3 start, Vector3 end, out DeliveryDetour? detour)
    {
        detour = null;
        var hazards = Hazards(field);
        if (Distance(hazards, start, end, false, out var blocked).HasValue) return true;
        return blocked is { } hit && PlanBypass(hazards, start, end, hit, out detour);
    }

    private bool PlanBypass(WalkHazards hazards, Vector3 start, Vector3 end, Blockage hit, out DeliveryDetour? detour)
    {
        detour = null;
        bool Usable(Vector3 p) => hazards.Risk(Point(p)) is >= 0 and < 2 && _navigation.IsOnNavMesh(p);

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
            if (!TryLane(side, forward, out var entry, out var exit)) continue;
            // Smoke often covers several lanes. Reject a blocked crossing
            // before asking for the walk to either end of it.
            if (best < double.PositiveInfinity && Point(start).DistanceTo(Point(entry)) +
                Point(entry).DistanceTo(Point(exit)) + Point(exit).DistanceTo(Point(end)) >= best) continue;
            if (Distance(hazards, entry, exit, false, out _) is not double b ||
                Distance(hazards, start, entry, false, out _) is not double a ||
                Distance(hazards, exit, end, false, out _) is not double c || a + b + c >= best) continue;
            best = a + b + c;
            detour = new DeliveryDetour(entry, exit);
        }
        return detour.HasValue;

        // A parallel lane may end just past the obstruction. Move only
        // the missing bends inward. Check the midpoint before spending
        // path requests on a short lane across a wide plume.
        bool TryLane(Vector3 side, Vector3 along, out Vector3 entry, out Vector3 exit)
        {
            entry = CellCenter(side - along * 2);
            exit = CellCenter(side + along * 2);
            bool canEnter = Usable(entry), canExit = Usable(exit);
            if (canEnter && canExit) return true;
            if (!Usable(CellCenter(side))) return false;
            if (!canEnter) entry = CellCenter(side - along);
            if (!canExit) exit = CellCenter(side + along);
            return (canEnter || Usable(entry)) && (canExit || Usable(exit));
        }
    }

    private static readonly int[] LateralOffsets = { 1, -1, 2, -2, 3, -3 };

    private static Vector3 CellCenter(Vector3 p) =>
        new(Mathf.Floor(p.x) + .5f, p.y, Mathf.Floor(p.z) + .5f);
}
