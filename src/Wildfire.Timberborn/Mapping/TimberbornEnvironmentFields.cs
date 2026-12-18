using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public sealed partial class TimberbornInitialEnvironmentCapture
{
    // Captures can outlive the native read buffers. Keep the changing floats in
    // private snapshots and reconstruct the public samples only on demand.
    private abstract class Field<T> : IReadOnlyList<T>
    {
        public abstract int Count { get; }
        public abstract T this[int index] { get; }
        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return this[i];
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // Match the exact 3D surface. Roots on a second terrace can have a
    // different moisture from both the ground below and the crown above.
    internal float SoilMoistureAt(int cell) => _soil.MoistureAt(cell);

    private sealed partial class SoilField : Field<TimberbornSurfaceSoilSample>
    {
        private readonly record struct Reading(float Moisture, float Contamination);
        private readonly int[] _cells;
        private readonly int[]? _slots;
        private readonly FieldReadings<Reading> _values;

        internal SoilField(CapturedTerrain terrain, IEnumerable<TimberbornSurfaceSoilSample> samples, SoilField? previous)
        {
            var rows = samples as List<TimberbornSurfaceSoilSample>;
            if (rows != null && previous?._slots is { } slots && rows.Count == slots.Length)
            {
                _values = new(rows.Count);
                int i = 0;
                for (; i < rows.Count; i++)
                {
                    var row = rows[i];
                    int slot = slots[i];
                    if (row.CellIndex != previous._cells[slot]) break;
                    _values[slot] = Read(row);
                }
                if (i == rows.Count)
                {
                    _cells = previous._cells;
                    _slots = slots;
                    return;
                }
            }

            var grid = terrain.Grid;
            int stride = grid.Width * grid.Height;
            var sorted = NativeFieldOrder.Soil(grid, samples, out _slots);
            _cells = new int[sorted.Length];
            _values ??= new(sorted.Length);
            for (int i = 0; i < sorted.Length; i++)
            {
                int cell = sorted[i].CellIndex;
                grid.FromIndex(cell);
                if (i > 0 && cell == _cells[i - 1]) throw new ArgumentException("Duplicate native surface identity.");
                if (terrain.OwnedDomain is { } domain && cell / stride > domain.TerrainGrid.Depth)
                    throw new ArgumentException("Native surface geometry exceeds its captured terrain domain.");
                if (terrain.Contains(cell) || cell < stride || !terrain.Contains(cell - stride))
                    throw new ArgumentException($"Invalid surface at {grid.FromIndex(cell)}.");
                _cells[i] = cell;
                _values[i] = Read(sorted[i]);
            }

            // The native tile walk interleaves heights. Cache its permutation
            // only for repeatable list input. Never re-enumerate a stream.
            if (rows == null || _slots is not null) return;
            _slots = new int[rows.Count];
            for (int i = 0; i < rows.Count; i++) _slots[i] = Array.BinarySearch(_cells, rows[i].CellIndex);
        }

        private static Reading Read(TimberbornSurfaceSoilSample row)
        {
            if (!NonnegativeFinite(row.Moisture) || !NonnegativeFinite(row.Contamination) ||
                row.IsMoist != (row.Moisture > 0) || row.IsContaminated != (row.Contamination > 0))
                throw new ArgumentException($"Invalid surface reading {row}.");
            return new(row.Moisture, row.Contamination);
        }

        internal float MoistureAt(int cell)
        {
            int slot = Array.BinarySearch(_cells, cell);
            return slot < 0 ? 0 : _values[slot].Moisture;
        }

        internal bool SharesGeometry(SoilField other) => ReferenceEquals(_cells, other._cells);
        internal bool SameCells(SoilField other) => SharesGeometry(other) || _cells.AsSpan().SequenceEqual(other._cells);
        internal bool Contains(int cell) => Array.BinarySearch(_cells, cell) >= 0;
        public override int Count => _cells.Length;
        public override TimberbornSurfaceSoilSample this[int index]
        {
            get
            {
                var value = _values[index];
                return new(_cells[index], value.Moisture, value.Contamination, value.Moisture > 0, value.Contamination > 0);
            }
        }
    }

    private sealed partial class WaterField : Field<TimberbornWaterColumnSample>
    {
        private readonly record struct Site(int X, int Y, int Floor, int Ceiling);
        private readonly record struct Reading(float Depth, float Contamination, float Overflow);
        private readonly Site[] _sites;
        private readonly FieldReadings<Reading> _values;

        internal WaterField(FireGrid grid, IEnumerable<TimberbornWaterColumnSample> samples, WaterField? previous)
        {
            if (previous != null && samples is List<TimberbornWaterColumnSample> rows && rows.Count == previous.Count)
            {
                _values = new(rows.Count);
                int i = 0;
                for (; i < rows.Count; i++)
                {
                    var row = rows[i];
                    ref readonly var site = ref previous._sites[i];
                    if (row.X != site.X || row.Y != site.Y || row.Floor != site.Floor || row.Ceiling != site.Ceiling) break;
                    _values[i] = Read(row);
                }
                if (i == rows.Count)
                {
                    _sites = previous._sites;
                    return;
                }
            }

            var sorted = NativeFieldOrder.Water(samples);
            _sites = new Site[sorted.Length];
            _values ??= new(sorted.Length);
            for (int i = 0; i < sorted.Length; i++)
            {
                var row = sorted[i];
                if (row.X < 0 || row.X >= grid.Width || row.Y < 0 || row.Y >= grid.Height ||
                    row.Floor < 0 || row.Ceiling <= row.Floor || row.Ceiling > byte.MaxValue ||
                    i > 0 && row.X == _sites[i - 1].X && row.Y == _sites[i - 1].Y && row.Floor < _sites[i - 1].Ceiling)
                    throw new ArgumentException($"Malformed native water column {row}.");
                _sites[i] = new(row.X, row.Y, row.Floor, row.Ceiling);
                _values[i] = Read(row);
            }
        }

        private static Reading Read(TimberbornWaterColumnSample row)
        {
            if (!NonnegativeFinite(row.Depth) || !NonnegativeFinite(row.Contamination) || !NonnegativeFinite(row.Overflow))
                throw new ArgumentException($"Invalid water reading {row}.");
            return new(row.Depth, row.Contamination, row.Overflow);
        }

        internal bool SharesGeometry(WaterField other) => ReferenceEquals(_sites, other._sites);
        public override int Count => _sites.Length;
        public override TimberbornWaterColumnSample this[int index]
        {
            get
            {
                var site = _sites[index];
                var value = _values[index];
                return new(site.X, site.Y, site.Floor, site.Ceiling, value.Depth, value.Contamination, value.Overflow);
            }
        }

        // The same slot in a shared site array has the same tile, floor and
        // ceiling. Equal rounded depths therefore cover the same cells, even
        // where a ceiling clips the column. A miss still needs the soil rules.
        internal bool SameLiquidLayers(WaterField other)
        {
            if (!SharesGeometry(other)) return false;
            int next = 0;
            while (true)
            {
                int index = NextWet(next);
                if (index != other.NextWet(next)) return false;
                if (index == Count) return true;
                var left = _values[index];
                var right = other._values[index];
                if (Math.Ceiling(left.Depth) != Math.Ceiling(right.Depth) ||
                    (left.Contamination > 0) != (right.Contamination > 0)) return false;
                next = index + 1;
            }
        }

        private int NextWet(int index)
        {
            index = _values.NextStored(index);
            while (index < Count && _values[index].Depth == 0)
                index = _values.NextStored(index + 1);
            return index;
        }

        internal bool TryReadWet(ref int index, out TimberbornWaterColumnSample column)
        {
            index = NextWet(index);
            if (index < Count)
            {
                column = this[index++];
                return true;
            }
            column = default;
            return false;
        }
    }
}
