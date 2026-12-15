using static Wildfire.Core.IgnitionFootprint;

namespace Wildfire.Core;

/// <summary>One occupied shape per selected object. A spark never skips a wet foot to light the crown.</summary>
public readonly record struct BurnSite(Guid Owner, int Cell);

public readonly record struct BurnMaterial(uint PackedState, bool ExplosiveStock, bool ContaminatedStock = false,
    bool OilTank = false);

public sealed record PlannedBurn(BurnSite[] Sites, int Wet, int Hot, int Empty, int BorderTiles,
    int DownwindTiles, int OverheadTiles, FireSimWind Wind, bool TaintedFuel)
{
    public const int ConnectedTileLimit = 100;
    public bool ExplosiveStock { get; init; }
    public bool OilTank { get; init; }
    public int OutsideResponseRange { get; init; }
    public int ConnectedTiles { get; init; }
    public BurnPlantExposure Plants { get; init; }

    public static PlannedBurn Inspect(FireGrid grid, IReadOnlyList<ushort> field, FireSimWind wind,
        IEnumerable<IgnitionFootprint> objects, Func<int, BurnMaterial>? materialAt = null,
        IEnumerable<BurnPlant>? livePlants = null)
    {
        if (grid.CellCount != field.Count) throw new ArgumentException("Incomplete fire field.", nameof(field));
        wind = wind.Normalized();
        var sites = new List<BurnSite>();
        var footprint = new HashSet<int>();
        var roots = new HashSet<int>();
        int wet = 0, hot = 0, empty = 0;
        foreach (var shape in objects)
        {
            if (shape.FirstFueledBase(grid, field) is not { } root) { empty++; continue; }
            if (shape.Cells.Any(i => PackedCell.Heat(field[i]) != 0 || PackedCell.BurningLevel(field[i]) != 0))
            { hot++; continue; }
            if (PackedCell.Water(field[root]) != 0) { wet++; continue; }
            if (roots.Add(root)) sites.Add(new(shape.Owner, root));
            foreach (int i in shape.Cells)
                if (HasFuel(field[i])) footprint.Add(i);
        }

        // Inspect all heights. Count a neighbouring tile once regardless of canopy height
        // or how many selected objects touch it. This is exposure, not a spread forecast.
        int layer = grid.Width * grid.Height;
        var border = new HashSet<int>();
        var downwind = new HashSet<int>();
        var above = new HashSet<int>();
        bool explosiveStock = false, oilTank = false;
        var sources = new HashSet<(int X, int Y)>();
        foreach (int i in footprint)
        {
            CheckSource(i);
            var (x, y, z) = grid.FromIndex(i);
            if (z + 1 < grid.Depth && OutsideFuel(i + layer)) above.Add(i % layer);
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if ((uint)(x + dx) >= grid.Width || (uint)(y + dy) >= grid.Height) continue;
                int j = i + dx + dy * grid.Width;
                if (!OutsideFuel(j)) continue;
                border.Add(j % layer);
                if (wind.DirectionX * dx + wind.DirectionY * dy > 0f) downwind.Add(j % layer);
            }
        }
        return new(sites.OrderBy(s => s.Cell).ToArray(), wet, hot, empty, border.Count, downwind.Count, above.Count, wind, sources.Count != 0)
        {
            ExplosiveStock = explosiveStock,
            OilTank = oilTank,
            ConnectedTiles = CountConnectedTiles(grid, field, footprint),
            Plants = sources.Count > 0 && livePlants != null
                ? BurnPlantExposure.Measure(grid, wind, sources, livePlants)
                : default
        };

        bool OutsideFuel(int i)
        {
            if (footprint.Contains(i) || !HasFuel(field[i])) return false;
            CheckSource(i);
            return true;
        }

        void CheckSource(int i)
        {
            if (materialAt == null) return;
            var material = materialAt(i);
            explosiveStock |= material.ExplosiveStock;
            oilTank |= material.OilTank;
            if (!material.ContaminatedStock && !WildfireMaterialFieldState.Unpack(material.PackedState).EmitsTaintedSmoke) return;
            var (x, y, _) = grid.FromIndex(i);
            sources.Add((x, y));
        }
    }

    // Follow touching fuel, including vertical paths through crowns and floors.
    // Stop at the displayed lower bound even on a fully planted map.
    private static int CountConnectedTiles(FireGrid grid, IReadOnlyList<ushort> field, HashSet<int> footprint)
    {
        if (footprint.Count == 0) return 0;
        int layer = grid.Width * grid.Height;
        var seen = new HashSet<int>(footprint);
        var pending = new Stack<int>(footprint);
        var columns = new HashSet<int>(footprint.Select(i => i % layer));
        int selected = columns.Count;
        while (pending.Count > 0)
        {
            int i = pending.Pop();
            var (x, y, z) = grid.FromIndex(i);
            if (z > 0) Visit(i - layer);
            if (z + 1 < grid.Depth) Visit(i + layer);
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if ((uint)(x + dx) >= grid.Width || (uint)(y + dy) >= grid.Height) continue;
                Visit(i + dx + dy * grid.Width);
            }
            if (columns.Count - selected >= ConnectedTileLimit) return ConnectedTileLimit;
        }
        return columns.Count - selected;

        void Visit(int i)
        {
            if (!HasFuel(field[i]) || !seen.Add(i)) return;
            columns.Add(i % layer);
            pending.Push(i);
        }
    }
}
