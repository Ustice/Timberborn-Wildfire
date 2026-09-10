using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

// Legacy import retirement only. It must never replenish another body's spent fuel.
internal sealed class TimberbornVacatedFuelCells
{
    private readonly HashSet<TimberbornCellCoordinates> _pending = new();
    internal bool HasPending => _pending.Count > 0;
    internal void Add(IEnumerable<TimberbornCellCoordinates> cells) => _pending.UnionWith(cells);
    internal void Clear() => _pending.Clear();

    internal void Flush(FireGrid grid, IEnumerable<TimberbornCellSource> currentSources,
        ITimberbornFireChangeQueue queue)
    {
        if (!HasPending) return;
        var mapped = new TimberbornFireCellMapper().CreateMappedCells(grid,
            currentSources.Where(source => _pending.Contains(source.Coordinates)))
            .ToDictionary(cell => cell.CellIndex, cell => cell.PackedCell);
        int count = 0;
        foreach (var coordinates in _pending.OrderBy(c => c.Z).ThenBy(c => c.Y).ThenBy(c => c.X))
        {
            int index = grid.ToIndex(coordinates.X, coordinates.Y, coordinates.Z);
            ushort current = mapped.GetValueOrDefault(index);
            if (PackedCell.Fuel(current) != 0) continue;
            queue.RegisterChange(new FireSimChange(index,
                SetFuel: 0, SetFlammability: (byte)PackedCell.Flammability(current),
                SetTerrain: (byte)PackedCell.Terrain(current), SetBurningLevel: 0),
                "native_tree_fuel_retirement", shouldLog: false);
            count++;
        }
        _pending.Clear();
        if (count > 0) queue.LogRegisteredChanges("native_tree_fuel_retirement", count);
    }
}
