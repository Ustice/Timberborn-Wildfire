using Timberborn.Navigation;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

public sealed partial class FireSafetyField
{
    internal bool CanWander(Vector3 start, IReadOnlyList<PathCorner> path, int next)
    {
        if (!TryObserve(out var field)) return false;
        var walk = FireWalk.ForIdleRetreat(Hazards(field), Point(start));
        for (int i = next; i < path.Count; i++)
            if (!walk.Advance(Point(path[i].Position))) return false;
        return walk.CanStop;
    }

    // Only called for an exposed wanderer whose native route is unsafe.
    // Check the cheapest exits first, including stairs to an adjacent level.
    internal bool TryFindRefuge(Vector3 start, out Vector3 end)
    {
        end = default;
        if (!TryObserve(out var field)) return false;
        var hazards = Hazards(field);
        var center = CellCenter(start);
        center.y = Mathf.Floor(start.y);
        int searches = 0;
        foreach (var offset in RefugeOffsets)
        {
            var target = center + offset;
            if (hazards.Risk(Point(target)) is < 0 or >= 2 || !OnMesh(target)) continue;
            if (++searches > 12) break;
            _path.Clear();
            if (!_navigation.FindPath(start, target, _path) || _path.Count == 0 ||
                !_navigation.InStoppingProximity(_path[_path.Count - 1].Position, target) ||
                !CanWander(start, _path, 0)) continue;
            end = target;
            return true;
        }
        return false;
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
