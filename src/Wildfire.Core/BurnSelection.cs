namespace Wildfire.Core;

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
}
