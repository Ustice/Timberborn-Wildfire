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
        if (!field.Ready || !field.TryObserve(out var observation) || !field.IsBurning(FireCell)) return false;
        var coordinate = new FireGrid(observation.Width, observation.Height, observation.Depth).FromIndex(FireCell);
        center = new Vector3(coordinate.X + .5f, coordinate.Z, coordinate.Y + .5f);
        return true;
    }

    internal BorrowedWaterTrip? Redirect(Vector3 origin, Vector3 from) =>
        Bell is not null && Bell && Authorization is not null && Authorized &&
        Bell.Mobilization.TryRedirect(Bell, origin, from, out var target)
            ? this with { FireCell = target.CellIndex, Approach = target.Approach }
            : null;

    // The crew may reach its bank after the fire has spread to it. Check the
    // actual stopping position as well as the planned bank. A verified pickup
    // needs no second walk if a flame is already in throwing range.
    internal BorrowedWaterTrip FromShore(FireSafetyField field, Vector3 origin, Vector3 station, Vector3 actual)
    {
        const float range = FireBellStation.ResponseRange;
        if (!field.AtSafeEndpoint(actual, Shore) || !field.SafePosition(Shore) ||
            (Shore - origin).sqrMagnitude > range * range || !field.TryObserve(out var observation)) return this;

        var grid = new FireGrid(observation.Width, observation.Height, observation.Depth);
        float best = float.PositiveInfinity;
        int chosen = -1;
        // Shore is a ground tile center. Only inspect the local throw volume.
        for (int z = (int)Shore.y; z <= Math.Min(grid.Depth - 1, (int)Shore.y + 2); z++)
        for (int y = Math.Max(0, (int)Shore.z - 2); y <= Math.Min(grid.Height - 1, (int)Shore.z + 2); y++)
        for (int x = Math.Max(0, (int)Shore.x - 2); x <= Math.Min(grid.Width - 1, (int)Shore.x + 2); x++)
        {
            int index = grid.ToIndex(x, y, z);
            if (PackedCell.BurningLevel(observation.Cells[index]) == 0) continue;
            var center = new Vector3(x + .5f, z, y + .5f);
            float distance = (center - actual).sqrMagnitude;
            if (distance >= best || (center - station).sqrMagnitude > range * range ||
                !WardenTargetSelector.InReach(center, Shore) || !WardenTargetSelector.InReach(center, actual)) continue;
            best = distance;
            chosen = index;
        }
        return chosen < 0 ? this : this with { FireCell = chosen, Approach = Shore };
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
