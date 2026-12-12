using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

/// <summary>One finite intent; native source and equipment own all quantities.</summary>
internal sealed record BorrowedWaterTrip(NaturalWaterSourceFactory Sources, TimberbornNaturalWaterSource Source,
    Vector3 Shore, int FireCell, Vector3 Approach, Inventory ReturnInventory, Func<bool>? Authorization = null)
{
    internal bool Authorized => Authorization?.Invoke() ?? true; // Explicit QA trips have their separate admission gate.
    // Waiting actors may use credited water after the river column drains; pickup enforces actual availability.
    internal bool SourceUsable => Sources.IsAccessible(Source, Shore);
    internal bool TargetUsable(FireSafetyField field) => TargetUsable(field, out _);

    internal bool TargetUsable(FireSafetyField field, out Vector3 center)
    {
        center = default;
        if (!field.Ready || !field.TryObserve(out var observation) || !field.IsBurning(FireCell)) return false;
        var coordinate = new FireGrid(observation.Width, observation.Height, observation.Depth).FromIndex(FireCell);
        center = new Vector3(coordinate.X + .5f, coordinate.Z, coordinate.Y + .5f);
        return WardenTargetSelector.InReach(center, Approach) && field.SafePosition(Approach);
    }
}
