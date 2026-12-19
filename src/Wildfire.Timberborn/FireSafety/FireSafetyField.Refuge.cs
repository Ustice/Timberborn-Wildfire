using Timberborn.Navigation;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

public sealed partial class FireSafetyField
{
    internal bool CanWander(Vector3 start, IReadOnlyList<PathCorner> path, int next, Vector3? onward = null)
    {
        if (!TryObserve(out var field)) return false;
        var walk = FireWalk.ForIdleRetreat(Hazards(field), Point(start));
        for (int i = next; i < path.Count; i++)
            if (!walk.Advance(Point(path[i].Position))) return false;
        if (onward.HasValue && (next >= path.Count ||
            !Follow(ref walk, path[path.Count - 1].Position, onward.Value))) return false;
        return walk.CanStop;
    }

    // Only search for an exposed wanderer whose native route is unsafe.
    // Limit path queries even if the fire extends over an entire hillside.
    internal bool TryFindRefuge(Vector3 start, out Vector3 first, out Vector3? onward)
    {
        first = default;
        onward = null;
        if (!TryObserve(out var field)) return false;
        var hazards = Hazards(field);
        var center = CellCenter(start);
        center.y = Mathf.Floor(start.y);
        var origin = FireWalk.ForIdleRetreat(hazards, Point(start));
        Vector3? nearest = null;
        int searches = 0;
        foreach (var offset in RefugeOffsets)
        {
            var target = center + offset;
            if (hazards.Risk(Point(target)) is < 0 or >= 2 || !OnMesh(target)) continue;
            if (++searches > 8) break;
            nearest ??= target;
            var walk = origin;
            if (!Follow(ref walk, start, target) || !walk.CanStop) continue;
            first = target;
            return true;
        }
        if (nearest is not { } end) return false;

        // Timberborn's shortest route can cut across the fire. Validate
        // both legs against one exposure allowance before starting either.
        foreach (var offset in RetreatOffsets)
        {
            var bend = center + offset;
            var walk = origin;
            if (!OnMesh(bend) || !Follow(ref walk, start, bend) ||
                !Follow(ref walk, bend, end) || !walk.CanStop) continue;
            first = bend;
            onward = end;
            return true;
        }
        return false;
    }

    private bool Follow(ref FireWalk walk, Vector3 from, Vector3 to)
    {
        _path.Clear();
        if (!_navigation.FindPath(from, to, _path) || _path.Count == 0 ||
            !_navigation.InStoppingProximity(_path[_path.Count - 1].Position, to)) return false;
        foreach (var corner in _path)
            if (!walk.Advance(Point(corner.Position))) return false;
        return walk.Advance(Point(to));
    }

    private static readonly Vector3[] RefugeOffsets =
        (from x in Enumerable.Range(-6, 13)
         from y in Enumerable.Range(-2, 5)
         from z in Enumerable.Range(-6, 13)
         let distance = x*x + z*z + 4*y*y
         where distance is > 0 and <= 36
         orderby distance
         select new Vector3(x, y, z)).ToArray();
}
