using Timberborn.MapIndexSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public sealed partial class TimberbornInitialEnvironmentCapture
{
    // The caller verified both the native terrain columns and their index mapping.
    // Liquid can change independently. A different site requires the full reader,
    // including its sorting, cleared-slot handling and overlap checks.
    internal TimberbornInitialEnvironmentCapture? RefreshLiveFields(
        List<(int Cell, int Index)> surfaces, ISoilMoistureService moisture, ISoilContaminationService contamination,
        MapIndexService indices, IThreadSafeWaterMap water, bool useRows)
    {
        var liquid = _water.Refresh(Grid, indices, water, useRows);
        if (liquid is null) return null;
        var soil = _soil.Refresh(surfaces, moisture, contamination);
        return soil is null ? null : new(this, soil, liquid);
    }

    internal IReadOnlyList<TimberbornSurfaceSoilSample> NativeSoilOrder => new SoilOrder(_soil);

    // Preserve the native audit order without keeping a second copy of the readings.
    private sealed class SoilOrder : Field<TimberbornSurfaceSoilSample>
    {
        private readonly SoilField _soil;
        internal SoilOrder(SoilField field) => _soil = field;
        public override int Count => _soil.Count;
        public override TimberbornSurfaceSoilSample this[int index] => _soil.AtNativeIndex(index);
    }

    private sealed partial class SoilField
    {
        private SoilField(SoilField previous, NativeFieldValues<float> values)
        {
            _cells = previous._cells;
            _slots = previous._slots;
            _values = values;
        }

        internal TimberbornSurfaceSoilSample AtNativeIndex(int index) => this[_slots![index]];

        internal SoilField? Refresh(List<(int Cell, int Index)> surfaces, ISoilMoistureService moisture,
            ISoilContaminationService contamination)
        {
            if (_slots is null || _slots.Length != surfaces.Count) return null;
            var values = new NativeFieldValues<float>(_values);
            for (int i = 0; i < values.Length; i++)
            {
                var (cell, index) = surfaces[i];
                int slot = _slots[i];
                if (_cells[slot] != cell) return null;
                float wet = moisture.SoilMoisture(index);
                float taint = contamination.Contamination(index);
                // Only all-positive-zero tuples have the exact default bits.
                // Keep signed zeros, trace moisture and any contamination.
                if ((BitConverter.SingleToInt32Bits(wet) | BitConverter.SingleToInt32Bits(taint)) == 0) continue;
                if (!NonnegativeFinite(wet) || !NonnegativeFinite(taint))
                    throw new ArgumentException($"Invalid native soil reading at {cell}.");
                values.Record(slot, wet, taint, BitConverter.SingleToInt32Bits(taint) != 0);
            }
            return new(this, values);
        }
    }

    private sealed partial class WaterField
    {
        private WaterField(Site[] sites, NativeFieldValues<Mixture> values)
        {
            _sites = sites;
            _values = values;
        }

        internal WaterField? Refresh(FireGrid grid, MapIndexService indices, IThreadSafeWaterMap water, bool useRows)
        {
            var values = new NativeFieldValues<Mixture>(_values);
            var columns = water.WaterColumns.AsSpan;
            int max = water.MaxColumnCount;
            int stride = indices.VerticalStride;
            // On the reviewed build, ColumnCount reads this exact byte array
            // and CellToIndex increments by one across each padded row.
            var counts = useRows ? water.ColumnCounts.AsSpan : default;
            int next = 0;
            for (int y = 0; y < grid.Height; y++)
            {
                int first = useRows ? indices.CellToIndex(new Vector2Int(0, y)) : 0;
                for (int x = 0; x < grid.Width; x++)
                {
                    int horizontal = useRows ? first + x : indices.CellToIndex(new Vector2Int(x, y));
                    int count = useRows ? counts[horizontal] : water.ColumnCount(horizontal);
                    if (count < 0 || count > max) throw new InvalidOperationException("Native water columns are not settled.");
                    for (int ordinal = 0; ordinal < count; ordinal++)
                    {
                        if (next >= values.Length) return null;
                        ref readonly var column = ref columns[checked(ordinal * stride + horizontal)];
                        int slot = next++;
                        ref readonly var site = ref _sites[slot];
                        if (site.X != x || site.Y != y || site.Floor != column.Floor || site.Ceiling != column.Ceiling)
                            return null;
                        if ((BitConverter.SingleToInt32Bits(column.WaterDepth) | BitConverter.SingleToInt32Bits(column.Contamination) |
                             BitConverter.SingleToInt32Bits(column.Overflow)) == 0) continue;
                        if (!NonnegativeFinite(column.WaterDepth) || !NonnegativeFinite(column.Contamination) ||
                            !NonnegativeFinite(column.Overflow))
                            throw new ArgumentException($"Invalid native water reading at ({x},{y},{column.Floor}).");
                        var mixture = new Mixture(column.Contamination, column.Overflow);
                        values.Record(slot, column.WaterDepth, mixture, mixture.Present);
                    }
                }
            }
            return next == values.Length ? new(_sites, values) : null;
        }
    }
}
