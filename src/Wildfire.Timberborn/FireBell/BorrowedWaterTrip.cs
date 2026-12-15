using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

/// <summary>One finite intent; native source and equipment own all quantities.</summary>
internal sealed record BorrowedWaterTrip(NaturalWaterSourceFactory Sources, TimberbornNaturalWaterSource? Source,
    Vector3 Shore, int FireCell, Vector3 Approach, Inventory ReturnInventory, Func<bool>? Authorization = null)
{
    internal FireBellStation? Bell { get; init; }
    internal bool Rerouted { get; init; }
    internal bool Authorized => Authorization?.Invoke() ?? true; // Explicit QA trips have their separate admission gate.
    // Waiting actors may use credited water after the river column drains; pickup enforces actual availability.
    internal bool SourceUsable => Source is not null && Sources.IsAccessible(Source, Shore);
    internal bool CanFetch => Source is { } source && SourceUsable && (Bell is null || Sources.CanFill(source));
    internal bool TargetUsable(FireSafetyField field) => TargetUsable(field, out _);

    internal bool TargetUsable(FireSafetyField field, out Vector3 center) =>
        TryBurningCenter(field, out center) && WardenTargetSelector.InReach(center, Approach) && field.SafePosition(Approach);

    private bool TryBurningCenter(FireSafetyField field, out Vector3 center)
    {
        center = default;
        if (!field.Ready || !field.TryObserve(out var observation) || !observation.CanSuppress(FireCell)) return false;
        var coordinate = new FireGrid(observation.Width, observation.Height, observation.Depth).FromIndex(FireCell);
        center = new Vector3(coordinate.X + .5f, coordinate.Z, coordinate.Y + .5f);
        return true;
    }

    internal BorrowedWaterTrip? Redirect(Vector3 origin, Vector3 from) =>
        Bell is not null && Bell && Authorization is not null && Authorized &&
        Bell.Mobilization.TryRedirect(Bell, origin, from, out var target)
            ? this with { FireCell = target.CellIndex, Approach = target.Approach }
            : null;

    // Verified banks and completed approaches are tile centers. A volunteer
    // can aim at a different flame without moving, including when a teammate
    // has already put out the original target. Never grant a second journey.
    internal BorrowedWaterTrip? AimFrom(FireSafetyField field, Vector3 origin, Vector3 station,
        Vector3 footing, Vector3 actual) =>
        field.AtSafeEndpoint(actual, footing) ? Aim(field, origin, station, footing, actual) : null;

    // Planning only. Keep the active walk, including the single reroute limit.
    // The executor still checks arrival and actual reach before spending water.
    internal BorrowedWaterTrip? KeepApproach(FireSafetyField field, Vector3 origin, Vector3 station) =>
        Authorization is not null && Authorized ? Aim(field, origin, station, Approach, Approach) : null;

    private BorrowedWaterTrip? Aim(FireSafetyField field, Vector3 origin, Vector3 station, Vector3 footing, Vector3 actual)
    {
        const float range = FireBellStation.ResponseRange;
        if ((footing - origin).sqrMagnitude > range * range || !field.SafePosition(footing) ||
            !field.TryObserve(out var observation)) return null;
        int chosen = ClosestFlame(observation, station, footing, actual);
        return chosen < 0 ? null : this with { FireCell = chosen, Approach = footing };
    }

    internal static int ClosestFlame(FireFieldObservation observation, Vector3 station, Vector3 footing, Vector3 actual)
    {
        const float range = FireBellStation.ResponseRange;
        var grid = new FireGrid(observation.Width, observation.Height, observation.Depth);
        float best = float.PositiveInfinity;
        int chosen = -1;
        // The local throw volume contains at most 75 cells.
        const int radius = WardenTargetSelector.ThrowRadius;
        int sx = (int)footing.x, sy = (int)footing.z, sz = (int)footing.y;
        for (int z = sz; z <= Math.Min(grid.Depth - 1, sz + WardenTargetSelector.VerticalReach); z++)
        for (int y = Math.Max(0, sy - radius); y <= Math.Min(grid.Height - 1, sy + radius); y++)
        for (int x = Math.Max(0, sx - radius); x <= Math.Min(grid.Width - 1, sx + radius); x++)
        {
            int index = grid.ToIndex(x, y, z);
            if (!observation.CanSuppress(index)) continue;
            var center = new Vector3(x + .5f, z, y + .5f);
            float distance = (center - actual).sqrMagnitude;
            if (distance >= best || (center - station).sqrMagnitude > range * range ||
                !WardenTargetSelector.InReach(center, footing) || !WardenTargetSelector.InReach(center, actual)) continue;
            best = distance;
            chosen = index;
        }
        return chosen;
    }

    // A route admitted before collection may be buried in smoke by pickup.
    // Keep the same fire, district, source, return binding and duty deadline.
    internal BorrowedWaterTrip? AlternateApproach(FireSafetyField field, Vector3 origin, Vector3 current)
    {
        if (Rerouted || Authorization is null || !Authorized || !TryBurningCenter(field, out var center)) return null;
        const float range = FireBellStation.ResponseRange;
        double shortest = double.PositiveInfinity;
        Vector3? best = null;
        foreach (var candidate in WardenTargetSelector.WorkingPositions(center))
        {
            if (candidate.Equals(Approach) || (candidate - origin).sqrMagnitude > range * range ||
                (candidate - current).sqrMagnitude >= shortest * shortest) continue;
            if (field.SafeDistance(current, candidate) is not double distance || distance >= shortest) continue;
            best = candidate;
            shortest = distance;
        }
        return best.HasValue ? this with { Approach = best.Value, Rerouted = true } : null;
    }
}
