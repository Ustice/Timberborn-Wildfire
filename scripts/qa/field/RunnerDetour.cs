#if RUNNER_DRILL
using Timberborn.Navigation;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// Only created when the native return walk crosses a burning tile.
// Each batch explores at most six points, with two native queries per point.
internal sealed class RunnerDetour(RunnerRoutes routes, GroveSite site, INavigationService nav,
    Vector3 start, Vector3 end, int blocked)
{
    private readonly DetourSearch search = new(site.Extent, blocked);
    private int queries;
    internal Vector3? Waypoint => search.Waypoint is int tile ? Point(tile) : null;

    internal bool Matches(Vector3 from, Vector3 to) => from == start && to == end;

    private Vector3 Point(int tile)
    {
        var cell = site.Position(tile);
        return new Vector3(cell.x + .5f, cell.z, cell.y + .5f);
    }

    private double? Measure(int tile)
    {
        if (!site.GroundAt(tile) || routes.StillBurning(tile)) return null;
        var point = Point(tile);
        if (!nav.IsOnNavMesh(point) || nav.InStoppingProximity(start, point)) return null;
        queries++;
        if (routes.Distance(nav, start, point) is not float first) return null;
        queries++;
        return first + routes.Distance(nav, point, end);
    }

    internal bool Advance(int step)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        int before = queries;
        search.Advance(6, Measure);
        timer.Stop();
        Debug.Log(FormattableString.Invariant($"ROUTE batch {step} blocked={blocked} paths={queries-before} ms={timer.Elapsed.TotalMilliseconds:F3}"));
        if (!search.Finished) return false;
        Debug.Log($"ROUTE detour {step} blocked={blocked} via={search.Waypoint ?? -1} paths={queries}");
        return true;
    }
}
#endif
