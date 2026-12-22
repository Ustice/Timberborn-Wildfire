using Timberborn.Common;
using Timberborn.MapIndexSystem;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

internal sealed class TimberbornAshSoilSourceMap
{
    private readonly MapIndexService _indices;
    private readonly IThreadSafeColumnTerrainMap _columns;
    private readonly float _maximum;
    private readonly Dictionary<int, float> _strongestByColumn = new();

    internal TimberbornAshSoilSourceMap(MapIndexService indices, IThreadSafeColumnTerrainMap columns, float maximum) =>
        (_indices, _columns, _maximum) = (indices, columns, maximum);

    internal TimberbornAshSoilSource[] Capture(FireGrid grid,
        IReadOnlyList<TimberbornTaintedAshSoilPoisoningCandidate> deposits, ReadOnlyArray<bool> barriers)
    {
        // Main thread only. Reuse storage, never the previous tick's mapping.
        _strongestByColumn.Clear();
        for (int i = 0; i < deposits.Count; i++)
        {
            var entry = deposits[i];
            if (entry.Strength > TimberbornAshFieldService.MaxStrength)
                throw new InvalidOperationException("Ash soil source exceeds authoritative ash capacity.");
            var (x, y, z) = grid.FromIndex(entry.CellIndex);
            int horizontal = _indices.CellToIndex(new Vector2Int(x, y));
            if (!_columns.TryGetIndexAtCeiling(horizontal, z, out int column) || barriers[horizontal + z * _indices.VerticalStride]) continue;
            float strength = _maximum * entry.Strength / TimberbornAshFieldService.MaxStrength;
            if (!_strongestByColumn.TryGetValue(column, out float existing) || strength > existing)
                _strongestByColumn[column] = strength;
        }

        // Only this snapshot crosses into the parallel soil task.
        if (_strongestByColumn.Count == 0) return Array.Empty<TimberbornAshSoilSource>();
        var snapshot = new TimberbornAshSoilSource[_strongestByColumn.Count];
        int index = 0;
        foreach (var pair in _strongestByColumn)
            snapshot[index++] = new(pair.Key, pair.Value);
        return snapshot;
    }
}
