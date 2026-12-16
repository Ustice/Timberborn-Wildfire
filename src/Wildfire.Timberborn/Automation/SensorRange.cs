using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BuildingRange;
using Timberborn.MapStateSystem;
using Timberborn.SelectionSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Automation;

/// <summary>Show the surfaces inside the sampling volume when placing or selecting a sensor.</summary>
public sealed class SensorRange : BaseComponent, IAwakableComponent, IBuildingWithRange
{
    private readonly StackableBlockService _surfaces;
    private readonly MapSize _map;
    private readonly EntitySelectionService _selection;
    private BlockObject _block = null!;

    public SensorRange(StackableBlockService surfaces, MapSize map, EntitySelectionService selection)
    {
        _surfaces = surfaces;
        _map = map;
        _selection = selection;
    }

    // Timberborn combines ranges with the same name. Keep air and heat coverage separate.
    public string RangeName { get; private set; } = null!;

    public void Awake()
    {
        _block = GetComponent<BlockObject>();
        RangeName = GetComponent<HeatSensor>() ? "Wildfire.HeatSensor" : "Wildfire.AirQualitySensor";
    }

    public IEnumerable<Vector3Int> GetBlocksInRange()
    {
        if (!_block.Positioned || !(_block.IsPreview || _block.IsFinished)) yield break;
        // Placement can show gaps between sensors. Selecting a circuit must show
        // only the cells that can drive that particular signal.
        if (!_block.IsPreview && _selection.SelectedObject?.GetComponent<SensorRange>() is { } selected &&
            selected != this) yield break;

        var size = _map.TotalSize;
        var origin = _block.Coordinates;
        var box = LocalReadings.Bounds(new(size.x, size.y, size.z), origin.x, origin.y, origin.z);
        foreach (var surface in _surfaces.GetGroundOrStackableBlocks(Columns(), true))
            if (surface.z >= box.LowZ && surface.z <= box.HighZ) yield return surface;

        IEnumerable<Vector2Int> Columns()
        {
            for (int y = box.LowY; y <= box.HighY; y++)
            for (int x = box.LowX; x <= box.HighX; x++)
                yield return new(x, y);
        }
    }

    public IEnumerable<BaseComponent> GetObjectsInRange() => Array.Empty<BaseComponent>();
}
