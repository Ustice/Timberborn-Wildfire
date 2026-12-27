using Timberborn.BlockSystem;
using Timberborn.Localization;
using Timberborn.RangedEffectBuildingUI;
using Timberborn.SelectionSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Fan;

internal readonly record struct FanLine(Vector3Int First, Vector3Int Direction, int Count)
{
    internal Vector3Int At(int slot) => First + Direction * slot;
    internal Vector3Int? Outlet => Count < 2 ? null : At(Count - 1);

    // Native range can extend beyond the current fire grid or meet terrain
    // in the settled field. Only the uninterrupted prefix can move smoke.
    internal int Sample(FireGrid grid, FireFieldObservation field, Span<FanCell> cells)
    {
        int count = 0;
        for (; count < Count; ++count)
        {
            var p = At(count);
            if (!TimberbornEntityComponentCells.IsInsideGrid(p, grid)) break;
            int index = grid.ToIndex(p.x, p.y, p.z);
            if (PackedCell.Terrain(field.Cells[index]) != 0) break;
            cells[count] = new(index, WildfireTransportFieldState.Unpack(field.TransportFields[index]));
        }
        return count;
    }
}

// Both directions start in front of the fan at head height, even over a trench.
// Use the same obstruction test for the range outline and the simulation.
public sealed class FanRange : AirflowRange
{
    private readonly ITerrainService _terrain;
    private readonly IBlockService _blocks;
    private readonly IThreadSafeWaterMap _water;
    private readonly StackableBlockService _surfaces;

    public FanRange(ITerrainService terrain, IBlockService blocks, IThreadSafeWaterMap water, StackableBlockService surfaces,
        ILoc loc, EntitySelectionService selection, RangeTileMarkerService markers)
        : base(loc, selection, markers, "Wildfire.SmokeFan.NoOutlet")
    {
        _terrain = terrain;
        _blocks = blocks;
        _water = water;
        _surfaces = surfaces;
    }

    public override string RangeName => "Wildfire.SmokeFan.Air";

    public int Trace(Span<Vector3Int> cells)
    {
        if (cells.Length < FanDraft.Reach) throw new ArgumentException("Expected space for the outlet.", nameof(cells));
        var line = CurrentLine();
        for (int i = 0; i < line.Count; ++i) cells[i] = line.At(i);
        return line.Count;
    }

    internal FanLine CurrentLine()
    {
        var block = GetComponent<BlockObject>();
        if (!block.Positioned) return default;
        var first = block.TransformCoordinates(new Vector3Int(0, 1, 1));
        var direction = GetComponent<SmokeFan>().Updraft
            ? new Vector3Int(0, 0, 1)
            : block.TransformCoordinates(new Vector3Int(0, 2, 1)) - first;
        return OpenLine(first, direction);
    }

    internal FanLine OpenLine(Vector3Int first, Vector3Int direction)
    {
        // A single clear cell has no outlet. Never advertise it as protected.
        for (int i = 0; i < FanDraft.Reach; ++i)
        {
            var p = first + direction * i;
            if (!_terrain.Contains(p) || _terrain.Underground(p) || _blocks.AnyObjectAt(p) ||
                _water.CellIsUnderwater(p)) return i < 2 ? default : new(first, direction, i);
        }
        return new(first, direction, FanDraft.Reach);
    }

    protected override IEnumerable<Vector3Int> Surfaces()
    {
        var line = CurrentLine();
        if (line.Count == 0) yield break;
        foreach (var p in _surfaces.GetGroundOrStackableBlocks(Columns(line), true))
            if (p.z == line.First.z - 1) yield return p;
    }

    private static IEnumerable<Vector2Int> Columns(FanLine line)
    {
        for (int i = 0; i < line.Count; ++i)
        {
            var p = line.At(i);
            yield return new(p.x, p.y);
            if (line.Direction.z != 0) yield break;
        }
    }

    protected override bool HasCoverage() => CurrentLine().Outlet.HasValue;
}
