using Timberborn.Common;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>Marks inside one planter's native outline. Plant growth, soil, stock and claims stay live.</summary>
internal sealed class FertilizerPlots
{
    private readonly FertilizerOrders _orders;
    private readonly List<int> _cells = new();
    private FireGrid? _grid;
    private long _revision;

    internal FertilizerPlots(FertilizerOrders orders) => _orders = orders;

    internal void Invalidate() => _grid = null;

    internal IReadOnlyList<int> InRange(FireGrid grid, ReadOnlyHashSet<Vector3Int> tiles)
    {
        if (_grid == grid && _revision == _orders.Revision) return _cells;

        _cells.Clear();
        if (_orders.Count <= tiles.Count)
        {
            var marks = _orders.Cells;
            for (int i = 0; i < marks.Count; i++)
            {
                int cell = marks[i];
                if ((uint)cell >= grid.CellCount) continue;
                var (x, y, z) = grid.FromIndex(cell);
                if (tiles.Contains(new Vector3Int(x, y, z))) _cells.Add(cell);
            }
        }
        else
        {
            foreach (var tile in tiles)
            {
                if ((uint)tile.x >= grid.Width || (uint)tile.y >= grid.Height || (uint)tile.z >= grid.Depth) continue;
                int cell = grid.ToIndex(tile.x, tile.y, tile.z);
                if (_orders.Contains(cell)) _cells.Add(cell);
            }
            // Native hash order must never decide which plant gets the last unit of ash.
            _cells.Sort();
        }
        _grid = grid;
        _revision = _orders.Revision;
        return _cells;
    }
}
