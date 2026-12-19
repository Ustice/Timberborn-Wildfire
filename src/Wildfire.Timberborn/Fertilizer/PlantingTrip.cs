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
