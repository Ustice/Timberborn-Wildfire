using System;
using Timberborn.MapIndexSystem;
using Timberborn.SoilMoistureSystem;
using UnityEngine;
using Timberborn.TerrainSystem;

namespace Wildfire.Research;

// Native soil moisture can be positive while its two-bit fire field reads zero.
public sealed class OrchardWatch(ISoilMoistureService moisture, MapIndexService indices, IThreadSafeColumnTerrainMap columns)
{
    private long last = -1;
    public void Observe(long tick)
    {
        if (tick == last) return;
        last = tick;
        foreach (var root in Roots)
        {
            int horizontal = indices.CellToIndex(root);
            if (!columns.TryGetIndexAtCeiling(horizontal, 16, out int column))
                throw new InvalidOperationException("Missing upper soil");
            float level = moisture.SoilMoisture(column);
            float lower = moisture.SoilMoisture(horizontal);
            Debug.Log(FormattableString.Invariant($"OAK tick={tick} x={root.x} y={root.y} moisture={level:R} lower={lower:R}"));
        }
    }

    private static readonly Vector2Int[] Roots = { new(48, 58), new(65, 52), new(74, 55) };
}
