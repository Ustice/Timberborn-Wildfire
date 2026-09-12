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

    internal TimberbornAshSoilSourceMap(MapIndexService indices, IThreadSafeColumnTerrainMap columns, float maximum) =>
        (_indices, _columns, _maximum) = (indices, columns, maximum);

    internal TimberbornAshSoilSource[] Capture(FireGrid grid, IEnumerable<TimberbornAshFieldEntry> entries,
        ReadOnlyArray<bool> barriers)
    {
        var sources = new Dictionary<int, float>();
        foreach (var entry in entries)
        {
            if (entry.Quality != WildfireAshQuality.Tainted || entry.Strength <= 0) continue;
            if (entry.Strength > TimberbornAshFieldService.MaxStrength)
                throw new InvalidOperationException("Ash soil source exceeds authoritative ash capacity.");
            var (x, y, z) = grid.FromIndex(entry.CellIndex);
            int horizontal = _indices.CellToIndex(new Vector2Int(x, y));
            if (!_columns.TryGetIndexAtCeiling(horizontal, z, out int column) || barriers[horizontal + z * _indices.VerticalStride]) continue;
            float strength = _maximum * entry.Strength / TimberbornAshFieldService.MaxStrength;
            if (!sources.TryGetValue(column, out float existing) || strength > existing) sources[column] = strength;
        }
        return sources.Select(pair => new TimberbornAshSoilSource(pair.Key, pair.Value)).ToArray();
    }
}
