using Timberborn.Planting;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;

namespace Wildfire.Timberborn.Fertilizer;

// This short-lived reservation keeps a second planter out while the first
// fetches ash. Only Timberborn's own PlantBehavior starts the planting job.
internal sealed class PlantingTrip
{
    private readonly PlantingService _planting;
    private readonly NativePlanting _finder;
    private readonly PlantingSpot _spot;

    internal PlantingTrip(PlantingService planting, NativePlanting finder, PlantingSpot spot)
    {
        _planting = planting;
        _finder = finder;
        _spot = spot;
    }

    // Native reservations are transient. A saved delivery may reclaim only
    // its original plot if it is still offered to this type of planter.
    internal static PlantingTrip? Restore(PlantingService planting, NativePlanting? finder,
        Vector3Int plot, Func<string, bool> canPlant)
    {
        if (finder is null || planting.GetSpotAt(plot) is not { } spot || spot.PlantingBlocker ||
            !canPlant(spot.ResourceToPlant)) return null;
        var trip = new PlantingTrip(planting, finder, spot);
        return trip.CanPlant ? trip : null;
    }

    private bool _reserved;
    internal Vector3Int Ground => _spot.Coordinates;
    internal bool Current => _planting.GetResourceAt(Ground) == _spot.ResourceToPlant;
    internal bool CanPlant => Current && _finder.Valid(_spot, null);

    internal void Reserve()
    {
        _planting.ReservePlantingCoordinates(Ground);
        _reserved = true;
    }

    internal void Release()
    {
        if (!_reserved) return;
        _reserved = false;
        _planting.UnreservePlantingCoordinates(Ground);
    }
}
