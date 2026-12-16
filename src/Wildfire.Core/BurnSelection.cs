namespace Wildfire.Core;

/// <summary>Selected sparks and the connected fuel around them, before checking wind or stock.</summary>
public sealed record BurnPreview(BurnSite[] Sites, IReadOnlyList<int> LinkedCells, int ConnectedTiles)
{
    public static BurnPreview Trace(FireGrid grid, ReadOnlySpan<ushort> cells, IEnumerable<IgnitionFootprint> objects)
    {
        var field = new BurnCells(cells);
        var selection = BurnSelection.Pick(grid, field, objects);
        var linked = new List<int>();
        int count = selection.TraceFuel(grid, field, linked);
        return new(selection.Sites, linked, count);
    }
}

// A review holds an immutable observation. A pointer preview borrows the
// simulator's current plane for this call only, without copying the map.
internal readonly ref struct BurnCells
{
    private readonly ReadOnlySpan<ushort> _cells;
    private readonly IReadOnlyList<ushort>? _observation;

    internal BurnCells(ReadOnlySpan<ushort> cells) : this() => _cells = cells;
    internal BurnCells(IReadOnlyList<ushort> observation) : this() => _observation = observation;

    internal int Length => _observation?.Count ?? _cells.Length;
    internal ushort this[int i] => _observation is null ? _cells[i] : _observation[i];
}

internal sealed record BurnSelection(BurnSite[] Sites, HashSet<int> Fuel, int Wet, int Hot, int Empty)
{
    internal static BurnSelection Pick(FireGrid grid, BurnCells field, IEnumerable<IgnitionFootprint> objects)
    {
        if (grid.CellCount != field.Length) throw new ArgumentException("Incomplete fire field.", nameof(field));
        var sites = new List<BurnSite>();
        var footprint = new HashSet<int>();
        var roots = new HashSet<int>();
        int wet = 0, hot = 0, empty = 0;
        foreach (var shape in objects)
        {
            if (shape.FirstFueledBase(grid, field) is not { } root) { empty++; continue; }
            if (IsHot(shape, field)) { hot++; continue; }
            if (PackedCell.Water(field[root]) != 0) { wet++; continue; }
            if (roots.Add(root)) sites.Add(new(shape.Owner, root));
            foreach (int i in shape.Cells)
                if (IgnitionFootprint.HasFuel(field[i])) footprint.Add(i);
        }
        return new(sites.OrderBy(s => s.Cell).ToArray(), footprint, wet, hot, empty);
    }

    private static bool IsHot(IgnitionFootprint shape, BurnCells field)
    {
        foreach (int i in shape.Cells)
            if (PackedCell.Heat(field[i]) != 0 || PackedCell.BurningLevel(field[i]) != 0) return true;
        return false;
    }

    // Walk out from all selected shapes together so a limited preview shows
    // nearby contacts first. Fuel above a selected tile can link to a new
    // object even though the column itself doesn't add to the tile count.
    internal int TraceFuel(FireGrid grid, BurnCells field, List<int>? linked = null)
    {
        if (Fuel.Count == 0) return 0;
        int layer = grid.Width * grid.Height;
        var seen = new HashSet<int>(Fuel);
        var pending = new Queue<int>(Fuel);
        var columns = new HashSet<int>(Fuel.Select(i => i % layer));
        int selected = columns.Count;
        while (pending.Count > 0 && columns.Count - selected < PlannedBurn.ConnectedTileLimit)
        {
            int i = pending.Dequeue();
            var (x, y, z) = grid.FromIndex(i);
            if (z > 0) Visit(i - layer, field);
            if (z + 1 < grid.Depth) Visit(i + layer, field);
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if ((dx == 0 && dy == 0) || (uint)(x + dx) >= grid.Width || (uint)(y + dy) >= grid.Height) continue;
                Visit(i + dx + dy * grid.Width, field);
            }
        }
        return columns.Count - selected;

        void Visit(int i, BurnCells cells)
        {
            if (columns.Count - selected >= PlannedBurn.ConnectedTileLimit ||
                !IgnitionFootprint.HasFuel(cells[i]) || !seen.Add(i)) return;
            columns.Add(i % layer);
            linked?.Add(i);
            pending.Enqueue(i);
        }
    }
}
