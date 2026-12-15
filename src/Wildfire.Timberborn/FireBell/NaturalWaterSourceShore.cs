using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.Navigation;
using Timberborn.MapStateSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

// A deliberately narrow, fixed ground-level cardinal shoreline; the executor owns route/arrival.
internal sealed class NaturalWaterSourceShore
{
    private readonly ITerrainService _terrain;
    private readonly IBlockService _blocks;
    private readonly MapSize _map;
    private readonly IThreadSafeWaterMap _water;
    private readonly INavigationService _navigation;
    private readonly TimberbornWaterCreditBoundary _boundary;
    internal NaturalWaterSourceShore(ITerrainService terrain, IThreadSafeWaterMap water, INavigationService navigation,
        MapSize map, TimberbornWaterCreditBoundary boundary, IBlockService blocks)
    { _terrain = terrain; _water = water; _navigation = navigation; _map = map; _boundary = boundary; _blocks = blocks; }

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

    internal IEnumerable<(Vector3Int Input, Vector3 Shore)> Routes(Vector3 origin, Vector3 approach,
        Vector3 fire, int range, FireSafetyField field, IReadOnlyDictionary<Vector3Int, int> pending) =>
        Rank(Candidates(origin, range, pending), origin, approach, fire,
            (a, b) => field.SafeDistance(a, b));

    internal static IEnumerable<(Vector3Int Input, Vector3 Shore)> Rank(
        IEnumerable<(Vector3Int Input, Vector3 Shore)> candidates, Vector3 origin, Vector3 approach,
        Vector3 fire, Func<Vector3, Vector3, double?> distance)
    {
        var start = FireSafetyField.Point(origin);
        var end = FireSafetyField.Point(approach);
        // Volunteer equipment leaves native speed unchanged. Dry land can
        // border more than one intake, so check a given footing only once.
        var distances = new Dictionary<Vector3, double?>();
        bool FromBank(Vector3 shore) => WardenTargetSelector.InReach(fire, shore);
        double? Measure(Vector3 shore)
        {
            if (distances.TryGetValue(shore, out var cached)) return cached;
            var fetch = distance(origin, shore);
            // Keep a safe fallback walk in case the worker stops short or the
            // target changes. A throw from the bank needs no second walk.
            double? length = null;
            if (fetch.HasValue && distance(shore, approach) is { } walk)
                length = fetch.Value + (FromBank(shore) ? 0 : walk);
            distances.Add(shore, length);
            return length;
        }
        return WaterPickupSearch.ByDistance(candidates,
            candidate =>
            {
                var shore = FireSafetyField.Point(candidate.Shore);
                return start.DistanceTo(shore) + (FromBank(candidate.Shore) ? 0 : shore.DistanceTo(end));
            },
            candidate => Measure(candidate.Shore));
    }

    private IEnumerable<(Vector3Int Input, Vector3 Shore)> Candidates(Vector3 origin, int range,
        IReadOnlyDictionary<Vector3Int, int> pending)
    {
        var size = _map.TotalSize;
        if (!_boundary.TryReadSupply(out var unit, out var credits)) yield break;
        for (int x = Math.Max(0, (int)origin.x - range); x <= Math.Min(size.x - 1, (int)origin.x + range); x++)
        for (int y = Math.Max(0, (int)origin.z - range); y <= Math.Min(size.y - 1, (int)origin.z + range); y++)
        foreach (var input in _terrain.GetAllHeightsInCell(new Vector2Int(x, y)))
        {
            credits.TryGetValue(input, out float credit);
            float depth = Depth(input);
            if (depth == 0 && credit == 0) continue;
            pending.TryGetValue(input, out int ahead);
            if (!WaterPickupSearch.CanFill(depth, credit, unit, ahead)) continue;
            foreach (var point in Shores(input, size))
                if ((point - origin).sqrMagnitude <= range * range && IsSafeAccess(input, point))
                    yield return (input, point);
        }
    }

    private IEnumerable<Vector3> Shores(Vector3Int input, Vector3Int size)
    {
        foreach (var offset in Cardinal)
        {
            int sx = input.x + offset.x, sy = input.y + offset.y;
            if (sx < 0 || sy < 0 || sx >= size.x || sy >= size.y) continue;
            yield return new Vector3(sx + .5f, _terrain.GetTerrainHeight(new Vector3Int(sx, sy, 0)), sy + .5f);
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
