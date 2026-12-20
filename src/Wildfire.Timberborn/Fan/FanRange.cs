using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BuildingRange;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Fan;

// The fan blows horizontally at head height, including over trenches.
// Use the same obstruction test for the range outline and the simulation.
public sealed class FanRange : BaseComponent, IBuildingWithRange
{
    private readonly ITerrainService _terrain;
    private readonly IBlockService _blocks;
    private readonly IThreadSafeWaterMap _water;
    private readonly StackableBlockService _surfaces;

    public FanRange(ITerrainService terrain, IBlockService blocks, IThreadSafeWaterMap water, StackableBlockService surfaces)
    {
        _terrain = terrain;
        _blocks = blocks;
        _water = water;
        _surfaces = surfaces;
    }

    public string RangeName => "Wildfire.SmokeFan.Air";

    public int Trace(Span<Vector3Int> cells)
    {
        if (cells.Length < FanDraft.Reach) throw new ArgumentException("Expected space for the outlet.", nameof(cells));
        var block = GetComponent<BlockObject>();
        if (!block.Positioned) return 0;
        var first = block.TransformCoordinates(new Vector3Int(0, 1, 1));
        var direction = block.TransformCoordinates(new Vector3Int(0, 2, 1)) - first;
        int count = OpenLength(first, direction);
        for (int i = 0; i < count; ++i) cells[i] = first + direction * i;
        return count;
    }

    internal int OpenLength(Vector3Int first, Vector3Int direction)
    {
        // A single clear cell has no outlet. Never advertise it as protected.
        for (int i = 0; i < FanDraft.Reach; ++i)
        {
            var p = first + direction * i;
            if (!_terrain.Contains(p) || _terrain.Underground(p) || _blocks.AnyObjectAt(p) ||
                _water.CellIsUnderwater(p)) return i < 2 ? 0 : i;
        }
        return FanDraft.Reach;
    }

    public IEnumerable<Vector3Int> GetBlocksInRange()
    {
        var cells = new Vector3Int[FanDraft.Reach];
        int count = Trace(cells);
        if (count == 0) yield break;
        var columns = cells.Take(count).Select(p => new Vector2Int(p.x, p.y));
        foreach (var p in _surfaces.GetGroundOrStackableBlocks(columns, true))
            if (p.z == cells[0].z - 1) yield return p;
    }

    public IEnumerable<BaseComponent> GetObjectsInRange() => Array.Empty<BaseComponent>();
}
