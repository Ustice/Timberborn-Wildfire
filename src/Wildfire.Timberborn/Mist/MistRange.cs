using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.LevelVisibilitySystem;
using Timberborn.Localization;
using Timberborn.RangedEffectBuildingUI;
using Timberborn.SelectionSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mist;

// Placement and the live tower share a single strip centred on the two
// front pillars. The door occupies one of the two middle tiles.
public sealed class MistRange : AirflowRange
{
    private readonly ITerrainService _terrain;
    private readonly IThreadSafeWaterMap _water;
    private readonly ILevelVisibilityService _levels;

    public MistRange(ITerrainService terrain, IThreadSafeWaterMap water, ILevelVisibilityService levels,
        ILoc loc, EntitySelectionService selection, RangeTileMarkerService markers)
        : base(loc, selection, markers, "Wildfire.MistTower.NoGround")
    {
        _terrain = terrain;
        _water = water;
        _levels = levels;
    }

    public override string RangeName => "Wildfire.MistTower.Street";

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

    // Fallout needs terrain at the operator's level. A roof can support a
    // path but cannot hold a soil deposit. Cutaways only affect the outline.
    internal bool CanSpray(Vector3Int floor)
    {
        var head = floor + new Vector3Int(0, 0, 1);
        return floor.z > 0 && _terrain.Contains(head) && _terrain.OnGround(floor) &&
            !_terrain.Underground(head) && !_water.CellIsUnderwater(floor);
    }

    protected override IEnumerable<Vector3Int> Surfaces() =>
        TryLine(out var first, out var across) ? VisibleStrip(first, across) : Array.Empty<Vector3Int>();

    internal IEnumerable<Vector3Int> VisibleStrip(Vector3Int first, Vector3Int across)
    {
        if (first.z > _levels.MaxVisibleLevel) yield break;
        for (int i = 0; i < MistCurtain.Width; ++i)
        {
            var floor = first + across * i;
            if (CanSpray(floor)) yield return floor;
        }
    }

    internal bool CanReachGround => TryLine(out var first, out var across) && HasGround(first, across);

    protected override bool HasCoverage() => CanReachGround;

    internal bool HasGround(Vector3Int first, Vector3Int across)
    {
        for (int i = 0; i < MistCurtain.Width; ++i)
            if (CanSpray(first + across * i)) return true;
        return false;
    }
}
