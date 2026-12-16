namespace Wildfire.Core;

/// <summary>Selected sparks and connected fuel, before checking wind or stock.</summary>
public sealed record BurnPreview(BurnSite[] Sites, IReadOnlyList<int> LinkedCells, int ConnectedTiles,
    int Wet, int Hot, int Empty);

/// <summary>Reuse the search buffers across pointer moves. Only the result leaves this call.</summary>
public sealed class BurnPreviewTracer
{
    private readonly HashSet<int> _seen = new();
    private readonly HashSet<int> _columns = new();
    private readonly List<int> _queue = new();

    public BurnPreview Trace(FireGrid grid, ReadOnlySpan<ushort> cells, IEnumerable<IgnitionFootprint> objects)
    {
        var field = new BurnCells(cells);
        var selection = BurnSelection.Pick(grid, field, objects);
        int count = TraceFuel(grid, field, selection.Fuel);
        int start = selection.Fuel.Count;
        var linked = new int[_queue.Count - start];
        _queue.CopyTo(start, linked, 0, linked.Length);
        return new(selection.Sites, linked, count, selection.Wet, selection.Hot, selection.Empty);
    }

    // Review only. A partial trace cannot distinguish a break from fuel
    // that connects farther around the edge of the search.
    internal (int Connected, int? AcrossGap) Review(FireGrid grid, BurnCells field, HashSet<int> fuel)
    {
        int connected = TraceFuel(grid, field, fuel, sortSeeds: false);
        if (connected == PlannedBurn.ConnectedTileLimit) return (connected, null);

        int layer = grid.Width * grid.Height;
        var beyond = new HashSet<int>();
        foreach (int i in _queue)
        {
            var (x, y, _) = grid.FromIndex(i);
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                if (Math.Abs(dx) != 2 && Math.Abs(dy) != 2) continue;
                if ((uint)(x + dx) >= grid.Width || (uint)(y + dy) >= grid.Height) continue;
                int j = i + dx + dy * grid.Width;
                if (IgnitionFootprint.HasFuel(field[j]) && !_columns.Contains(j % layer))
                    beyond.Add(j % layer);
            }
        }
        return (connected, beyond.Count);
    }

    // Walk from all selected shapes together. Sorting preview seeds keeps
    // the visible frontier stable if the native picker changes its order.
    // A roof on a selected tile can reach another object in the same column.
    private int TraceFuel(FireGrid grid, BurnCells field, HashSet<int> fuel, bool sortSeeds = true)
    {
        _seen.Clear();
        _columns.Clear();
        _queue.Clear();
        int layer = grid.Width * grid.Height;
        foreach (int i in fuel)
        {
            _queue.Add(i);
            _seen.Add(i);
            _columns.Add(i % layer);
        }
        if (sortSeeds) _queue.Sort();
        int selected = _columns.Count;
        for (int cursor = 0; cursor < _queue.Count && _columns.Count - selected < PlannedBurn.ConnectedTileLimit; cursor++)
        {
            int i = _queue[cursor];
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
        return _columns.Count - selected;

        void Visit(int i, BurnCells cells)
        {
            if (_columns.Count - selected >= PlannedBurn.ConnectedTileLimit ||
                !IgnitionFootprint.HasFuel(cells[i]) || !_seen.Add(i)) return;
            _columns.Add(i % layer);
            _queue.Add(i);
        }
    }
}
