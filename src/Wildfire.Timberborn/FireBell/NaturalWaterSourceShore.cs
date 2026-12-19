using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.Navigation;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

internal readonly record struct BankSurvey(Vector3? Pickup, bool IntakeBlocked);

// A deliberately narrow, fixed ground-level cardinal shoreline; the executor owns route/arrival.
internal sealed class NaturalWaterSourceShore
{
    private readonly ITerrainService _terrain;
    private readonly IBlockService _blocks;
    private readonly MapSize _map;
    private readonly MapIndexService _indices;
    private readonly IThreadSafeWaterMap _water;
    private readonly INavigationService _navigation;
    private readonly TimberbornWaterCreditBoundary _boundary;

    internal NaturalWaterSourceShore(ITerrainService terrain, IThreadSafeWaterMap water, INavigationService navigation,
        MapSize map, TimberbornWaterCreditBoundary boundary, IBlockService blocks, MapIndexService indices)
    {
        _terrain = terrain;
        _water = water;
        _navigation = navigation;
        _map = map;
        _boundary = boundary;
        _blocks = blocks;
        _indices = indices;
    }

    internal bool CanFill(TimberbornNaturalWaterSource source)
    {
        if (!source.Ready) return false;
        var contract = _boundary.Contract!;
        return WaterPickupSearch.CanFill(Depth(source.Coordinate), contract.Buffer(source.Input).Clean, contract.WaterUnit);
    }

    private float Depth(Vector3Int input) => _water.CellIsUnderwater(input) ? _water.WaterDepth(input) : 0;

    internal bool IsUsable(Vector3Int input, Vector3 point) => IsSafeAccess(input, point) && _water.CellIsUnderwater(input);

    // River availability may change between native withdrawal and credit. Dry, valid footing must not.
    internal bool IsSafeAccess(Vector3Int input, Vector3 point)
    {
        if (!TryGetShore(input, point, _map.TotalSize, out var shore) ||
            !_terrain.OnGround(input) || !_terrain.OnGround(shore) ||
            !_water.TryGetColumnFloor(input, out int floor) || floor != input.z ||
            _water.CellIsUnderwater(shore)) return false;
        // NavMesh can route through a workplace interior (including large piles).
        // A volunteer needs open ground or a path, not a building's private access.
        if (_blocks.GetFirstObjectWithComponentAt<BuildingAccessible>(shore)) return false;
        float contamination = _water.ColumnContamination(input);
        return float.IsFinite(contamination) && contamination == 0 && _navigation.IsOnNavMesh(point);
    }

    internal static BankSurvey Nearest(Vector3 center, IEnumerable<(Vector3Int Input, Vector3 Shore)> candidates,
        Func<Vector3, bool> safe, Func<Vector3Int, Vector3, bool> usable)
    {
        float best = float.PositiveInfinity;
        Vector3? nearest = null;
        bool blocked = false;
        foreach (var (input, bank) in candidates)
        {
            float distance = (bank - center).sqrMagnitude;
            if (distance >= best || !safe(bank)) continue;
            // Several columns can share the same footing. Only a usable pair
            // establishes a distance bound for the remaining candidates.
            if (!usable(input, bank))
            {
                blocked = true;
                continue;
            }
            best = distance;
            nearest = bank;
        }
        return new(nearest, blocked && !nearest.HasValue);
    }

    internal IEnumerable<(Vector3Int Input, Vector3 Shore)>? Candidates(Vector3 origin, int range,
        IReadOnlyDictionary<Vector3Int, int> pending)
    {
        return _boundary.TryReadSupply(out var unit, out var credits)
            ? Banks(origin, range, Inputs(origin, range, unit, credits, pending)) : null;
    }

    private IEnumerable<(Vector3Int Input, Vector3 Shore)> Banks(Vector3 origin, int range, IEnumerable<Vector3Int> inputs)
    {
        var size = _map.TotalSize;
        foreach (var input in inputs)
        foreach (var offset in Cardinal)
        {
            int sx = input.x + offset.x, sy = input.y + offset.y;
            if (sx < 0 || sy < 0 || sx >= size.x || sy >= size.y) continue;
            var point = new Vector3(sx + .5f, _terrain.GetTerrainHeight(new Vector3Int(sx, sy, 0)), sy + .5f);
            if ((point - origin).sqrMagnitude <= range * range && IsSafeAccess(input, point))
                yield return (input, point);
        }
    }

    // An intake must match an actual water column floor. Visit the published
    // columns in height order instead of walking every voxel in each stack.
    // Still require native ground and include dry columns with pickup credit.
    internal IEnumerable<Vector3Int> Inputs(Vector3 origin, int range, float unit,
        IReadOnlyDictionary<Vector3Int, float> credits, IReadOnlyDictionary<Vector3Int, int> pending)
    {
        var size = _map.TerrainSize;
        var columns = _water.WaterColumns;
        int stride = _indices.VerticalStride;
        // The volunteer stands on land. Its adjacent water tile may be
        // one step farther out. Banks checks the actual 3D walking limit.
        int radius = range + 1;
        for (int x = Math.Max(0, (int)origin.x - radius); x <= Math.Min(size.x - 1, (int)origin.x + radius); x++)
        for (int y = Math.Max(0, (int)origin.z - radius); y <= Math.Min(size.y - 1, (int)origin.z + radius); y++)
        {
            int horizontal = _indices.CellToIndex(new Vector2Int(x, y));
            int count = _water.ColumnCount(horizontal);
            for (int layer = 0; layer < count; layer++)
            {
                var column = columns[horizontal + layer * stride];
                if (column.Floor >= size.z || column.Ceiling <= column.Floor ||
                    column.WaterDepth == 0 && credits.Count == 0) continue;
                var input = new Vector3Int(x, y, column.Floor);
                credits.TryGetValue(input, out float credit);
                if (column.WaterDepth == 0 && credit == 0) continue;
                pending.TryGetValue(input, out int ahead);
                if (WaterPickupSearch.CanFill(Depth(input), credit, unit, ahead) && _terrain.OnGround(input))
                    yield return input;
            }
        }
    }

    private static readonly Vector2Int[] Cardinal = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    internal static bool TryGetShore(Vector3Int input, Vector3 point, Vector3Int size, out Vector3Int shore)
    {
        shore = default;
        if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z) ||
            input.x < 0 || input.y < 0 || input.z < 0 || input.x >= size.x || input.y >= size.y || input.z >= size.z ||
            point.x < 0 || point.z < 0 || point.x >= size.x || point.z >= size.y || (point.y != input.z && point.y != input.z + 1) || point.y >= size.z) return false;
        shore = new((int)point.x, (int)point.z, (int)point.y);
        return point.x == shore.x + .5f && point.z == shore.y + .5f &&
            Math.Abs((long)shore.x - input.x) + Math.Abs((long)shore.y - input.y) == 1;
    }
}
