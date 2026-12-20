using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BuildingRange;
using Timberborn.MapStateSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mist;

// Placement and the live tower share a single strip centred on the two
// front pillars. The door occupies one of the two middle tiles.
public sealed class MistRange : BaseComponent, IBuildingWithRange
{
    private readonly MapSize _map;
    private readonly StackableBlockService _surfaces;
    public MistRange(MapSize map, StackableBlockService surfaces) { _map = map; _surfaces = surfaces; }
    public string RangeName => "Wildfire.MistTower.Street";

    internal bool TryLine(out Vector3Int start, out Vector3Int across)
    {
        start = across = default;
        var block = GetComponent<BlockObject>();
        if (!block.Positioned) return false;
        var point = GetComponent<BuildingAccessible>().CalculateAccess();
        var door = new Vector3Int(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.z), Mathf.RoundToInt(point.y));
        foreach (var p in TimberbornEntityComponentCells.OccupiedCoordinates(block))
        {
            var outward = door - p;
            if (outward.z != 0 || outward.sqrMagnitude != 1) continue;
            across = new Vector3Int(-outward.y, outward.x, 0);
            start = door - across * (MistCurtain.Width / 2);
            return true;
        }
        return false;
    }

    public IEnumerable<Vector3Int> GetBlocksInRange()
    {
        if (!TryLine(out var first, out var direction)) yield break;
        foreach (var p in _surfaces.GetGroundOrStackableBlocks(Columns(first, direction), true))
            if (p.z == first.z) yield return p;
    }

    private IEnumerable<Vector2Int> Columns(Vector3Int first, Vector3Int direction)
    {
        var size = _map.TotalSize;
        for (int i = 0; i < MistCurtain.Width; ++i)
        {
            var p = first + i * direction;
            if ((uint)p.x < size.x && (uint)p.y < size.y) yield return new Vector2Int(p.x, p.y);
        }
    }

    public IEnumerable<BaseComponent> GetObjectsInRange() => Array.Empty<BaseComponent>();
}
