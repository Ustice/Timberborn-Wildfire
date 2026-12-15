using System.Diagnostics;

namespace Wildfire.Timberborn.FireSafety;

// Compiled only in a marked disposable delivery trial. Count planner queries,
// excluding normal Walker movement and checks on arrival at a waypoint.
public sealed partial class FireSafetyField
{
    private readonly Stopwatch _planClock = new();
    private int _queries;

    partial void StartPlan()
    {
        _queries = 0;
        _planClock.Restart();
    }

    partial void CountPathQuery()
    {
        if (_planClock.IsRunning) _queries++;
    }

    partial void EndPlan(bool found, DeliveryDetour? detour)
    {
        _planClock.Stop();
        var result = !found ? "blocked" : detour.HasValue ? "bypass" : "direct";
#if WILDFIRE_WARDEN_HAZE
        const string role = "WARDEN";
#else
        const string role = "FARM";
#endif
        UnityEngine.Debug.Log(FormattableString.Invariant(
            $"{role}_PLAN {Revision} {result} {_queries} {_planClock.Elapsed.TotalMilliseconds:F4}"));
    }
}
