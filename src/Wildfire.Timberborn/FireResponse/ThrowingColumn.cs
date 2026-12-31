using UnityEngine;
using Wildfire.Timberborn.FireSafety;
using static Wildfire.Timberborn.FireResponse.WardenTargetSelector;

namespace Wildfire.Timberborn.FireResponse;

// All three rings drop water through the same column. Share clearance
// only within this search. The actual throw still checks the live roof.
internal sealed class ThrowingColumn
{
    private static readonly Vector3[][] Rings =
    {
        new Vector3[] { new(ThrowRadius, 0, 0), new(-ThrowRadius, 0, 0), new(0, 0, ThrowRadius), new(0, 0, -ThrowRadius) },
        new Vector3[] { new(1, 0, 1), new(-1, 0, 1), new(1, 0, -1), new(-1, 0, -1) },
        new Vector3[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }
    };

    private readonly FireSafetyField _field;
    private readonly Vector3 _fire;
    private int _clearThrough;
    private float _highest;

    internal ThrowingColumn(FireSafetyField field, Vector3 fire, float highest = float.PositiveInfinity)
    {
        _field = field;
        _fire = fire;
        _clearThrough = (int)fire.y;
        _highest = highest;
    }

    internal static int RingCount => Rings.Length;

    // A loaded runner gets one group of targets. Reserve it for fires with
    // at least one possible throwing stop inside the original duty sphere.
    // Test the level nearest work. A throw can go down any distance,
    // but only two levels up. Routes still need a real floor and clear drop.
    internal static bool HasStopInRange(Vector3 fire, ResponseArea duty)
    {
        var level = new Vector3(fire.x, MathF.Max(fire.y - VerticalReach, MathF.Round(duty.Center.y)), fire.z);
        foreach (var ring in Rings)
        foreach (var offset in ring)
            if (duty.Contains(level + offset)) return true;
        return false;
    }

    // Duty range stays centered on the workplace. For a loaded volunteer
    // the shortest safe walk so far also limits the remaining search.
    internal static IEnumerable<Vector3> VolunteerStops(FireSafetyField field, Vector3 fire, ResponseArea duty,
        VolunteerWalk? walk = null)
    {
        if (walk?.CanImproveAtOrAbove(fire, (int)fire.y - VerticalReach) == false) yield break;
        var column = new ThrowingColumn(field, fire, duty.Center.y + duty.Radius);
        foreach (var ring in Rings)
        foreach (var stop in column.Stops(ring, walk))
            if (duty.Contains(stop) && (walk is null || walk.CanImprove(stop))) yield return stop;
    }

    // The nearest stop may settle the ring without probing higher decks.
    // The caller owns the scratch list and finishes one ring at a time.
    internal IEnumerable<(Vector3 Stop, double LowerBound)> WardenStops(Vector3 from, int ringIndex,
        List<(Vector3 Stop, double LowerBound, int Order)> candidates)
    {
        var ring = Rings[ringIndex];
        var start = FireSafetyField.Point(from);
        var nearest = Nearest(from, ring);
        candidates.Clear();
        foreach (var stop in Stops(ring))
        {
            // Keep unsupported upper floors out of the Warden's distance sort.
            if (stop.y > _fire.y && !_field.OnMesh(stop)) continue;
            double bound = start.DistanceTo(FireSafetyField.Point(stop));
            if (stop.Equals(nearest)) yield return (stop, bound);
            else candidates.Add((stop, bound, candidates.Count));
        }
        candidates.Sort(static (a, b) =>
        {
            int byDistance = a.LowerBound.CompareTo(b.LowerBound);
            return byDistance != 0 ? byDistance : a.Order.CompareTo(b.Order);
        });
        foreach (var candidate in candidates) yield return (candidate.Stop, candidate.LowerBound);
    }

    // The same offsets repeat on each floor. Pick the closest possible
    // floor, breaking half-level ties toward the fire as Stops does.
    // A roof, map edge or missing deck may keep this stop out entirely.
    private Vector3 Nearest(Vector3 from, Vector3[] ring)
    {
        double floor = from.y > _fire.y ? Math.Ceiling(from.y - .5) : Math.Floor(from.y + .5);
        var center = _fire;
        center.y = (float)Math.Max(Math.Max(0, _fire.y - VerticalReach), floor);
        var start = FireSafetyField.Point(from);
        var nearest = center + ring[0];
        double best = start.DistanceTo(FireSafetyField.Point(nearest));
        for (int i = 1; i < ring.Length; i++)
        {
            var stop = center + ring[i];
            double distance = start.DistanceTo(FireSafetyField.Point(stop));
            if (distance >= best) continue;
            nearest = stop;
            best = distance;
        }
        return nearest;
    }

    private bool OpenAbove(int level)
    {
        if (level > _highest) return false;
        if (level <= _clearThrough) return true;
        if (!_field.OpenAbove(_fire, level))
        {
            _highest = level - 1;
            return false;
        }
        _clearThrough = level;
        return true;
    }

    private IEnumerable<Vector3> Stops(Vector3[] ring, VolunteerWalk? walk = null)
    {
        for (int below = 0; below <= VerticalReach && below <= _fire.y; below++)
        foreach (var offset in ring)
            yield return _fire + offset - new Vector3(0, below, 0);

        if (!_field.TryObserve(out var observation)) yield break;
        for (int z = (int)_fire.y + 1; z < observation.Depth; z++)
        {
            if (walk?.CanImproveAtOrAbove(_fire, z) == false || !OpenAbove(z)) yield break;
            var level = new Vector3(_fire.x, z, _fire.z);
            foreach (var offset in ring)
            {
                var stop = level + offset;
                if (stop.x >= 0 && stop.x < observation.Width && stop.z >= 0 && stop.z < observation.Height)
                    yield return stop;
            }
        }
    }
}

// A loaded volunteer compares all eligible stops, even across fires.
// Each shorter route rules out more distant floors.
internal sealed class VolunteerWalk
{
    private readonly Vector3 _from;
    private double _shortest = double.PositiveInfinity;

    internal VolunteerWalk(Vector3 from) => _from = from;
    internal bool Found => double.IsFinite(_shortest);
    internal bool AtStop => _shortest == 0;

    internal bool TryShorten(double? distance)
    {
        if (distance is not double length || length >= _shortest) return false;
        _shortest = length;
        return true;
    }

    internal bool CanImprove(Vector3 stop) => (stop - _from).sqrMagnitude < _shortest * _shortest;

    // The square spanning all three rings extends upward to the sky.
    // Its nearest point bounds every remaining walk, even from a high deck.
    // Ties keep the earlier stop.
    internal bool CanImproveAtOrAbove(Vector3 fire, int level)
    {
        if (!Found) return true;
        return CanImprove(new Vector3(
            Math.Clamp(_from.x, fire.x - ThrowRadius, fire.x + ThrowRadius),
            Math.Max(_from.y, level),
            Math.Clamp(_from.z, fire.z - ThrowRadius, fire.z + ThrowRadius)));
    }
}
