using System.Runtime.InteropServices;

namespace Wildfire.Core;

public enum FieldLayer { Heat, Fire, Smoke, Contamination }

/// <summary>The highest exposed reading per column through an inclusive cutaway level.</summary>
public sealed class FieldColumns
{
    // Smoke and contamination are a pair from one cell. Taking their maxima
    // independently can turn a clean cloud into a fictitious toxic one.
    public readonly record struct Reading(int X, int Y, int Z, int Value, byte Smoke = 0, byte Contamination = 0);

    private readonly List<Reading> _readings = new();
    private FireGrid _grid;
    private int[] _slots = Array.Empty<int>();
    public IReadOnlyList<Reading> Readings => _readings;
    public int Peak { get; private set; }
    public int? PeakCellIndex { get; private set; }
    // When the Fire map is empty, report the first level that would reveal a flame.
    public int? FireAboveCutaway { get; private set; }

    public int ValueAt(int x, int y) => ReadingAt(x, y)?.Value ?? 0;

    public Reading? ReadingAt(int x, int y)
    {
        if (_readings.Count == 0 || (uint)x >= (uint)_grid.Width || (uint)y >= (uint)_grid.Height) return null;
        int slot = _slots[y * _grid.Width + x];
        return slot == 0 ? null : _readings[slot - 1];
    }

    public void SampleHeat(FireGrid grid, IReadOnlyList<ushort> cells, int top, Func<int, int, int, bool> buried)
    {
        int end = Begin(grid, cells.Count, top);
        if (cells is PublishedPages<ushort> { FromStationarySnapshot: true } or
            PublishedPlane<ushort> { FromStationarySnapshot: true }) return;
        int start = 0;
        while (start < end && Chunk(cells, start, end) is { IsEmpty: false } chunk)
        {
            Scan(chunk, start);
            start += chunk.Length;
        }
        for (; start < end; start++) Check(start, cells[start]);

        void Scan(ReadOnlySpan<ushort> plane, int offset)
        {
            // Resolve coordinates and ask about terrain only for hot cells.
            const ulong heat = PackedCell.HeatMask * PackedFieldScan.FourCells;
            var groups = MemoryMarshal.Cast<ushort, ulong>(plane);
            for (int group = PackedFieldScan.Find(groups, 0, heat); group < groups.Length;
                 group = PackedFieldScan.Find(groups, group + 1, heat))
            {
                int first = 4 * group;
                for (int j = first; j < first + 4; j++) Check(offset + j, plane[j]);
            }
            for (int i = groups.Length * 4; i < plane.Length; i++) Check(offset + i, plane[i]);
        }

        void Check(int index, ushort word)
        {
            int heat = PackedCell.Heat(word);
            if (heat > 0) Record(index, heat, buried);
        }
    }

    public void SampleFire(FireGrid grid, IReadOnlyList<ushort> cells, int top, Func<int, int, int, bool> buried)
    {
        int end = Begin(grid, cells.Count, top);
        // Continue the same scan past an empty cutaway. Hidden flames never
        // become camera targets or contribute to the visible peak.
        for (int i = PackedCell.FindBurningFuel(cells); i >= 0; i = PackedCell.FindBurningFuel(cells, i + 1))
        {
            if (i < end)
            {
                Record(i, PackedCell.BurningLevel(cells[i]), buried);
                continue;
            }
            if (Peak > 0) break;
            var (x, y, z) = grid.FromIndex(i);
            if (buried(x, y, z)) continue;
            FireAboveCutaway = z;
            break;
        }
    }

    public void SampleAir(FireGrid grid, IReadOnlyList<uint> transport, int top,
        Func<int, int, int, bool> buried, FieldLayer layer) =>
        ScanAir(grid, transport, top, buried, layer, null);

    // Keep two real observations in one pass. The densest smoke can be clean
    // even when the route directly below it is blocked by a thin toxic plume.
    public void SampleAir(FireGrid grid, IReadOnlyList<uint> transport, int top,
        Func<int, int, int, bool> buried, FieldColumns contamination)
    {
        if (ReferenceEquals(this, contamination)) throw new ArgumentException("Distinct maps required.");
        contamination.Begin(grid, transport.Count, top);
        ScanAir(grid, transport, top, buried, FieldLayer.Smoke, contamination);
    }

    private void ScanAir(FireGrid grid, IReadOnlyList<uint> transport, int top,
        Func<int, int, int, bool> buried, FieldLayer layer, FieldColumns? contamination)
    {
        if (layer is not (FieldLayer.Smoke or FieldLayer.Contamination)) throw new ArgumentOutOfRangeException(nameof(layer));
        int end = Begin(grid, transport.Count, top);
        int start = 0;
        while (start < end && Chunk(transport, start, end) is { IsEmpty: false } chunk)
        {
            Scan(chunk, start);
            start += chunk.Length;
        }
        for (; start < end; start++) Check(start, transport[start]);

        void Scan(ReadOnlySpan<uint> words, int offset)
        {
            const ulong smoke = WildfireTransportFieldState.SmokeMask * PackedFieldScan.TwoTransportCells;
            var groups = MemoryMarshal.Cast<uint, ulong>(words);
            for (int group = PackedFieldScan.Find(groups, 0, smoke); group < groups.Length;
                 group = PackedFieldScan.Find(groups, group + 1, smoke))
            {
                int first = 2 * group;
                Check(offset + first, words[first]);
                Check(offset + first + 1, words[first + 1]);
            }
            if (words.Length % 2 != 0) Check(offset + words.Length - 1, words[^1]);
        }

        void Check(int index, uint word)
        {
            WildfireTransportFieldState.ReadSmoke(word, out byte density, out byte grade);
            int value = layer == FieldLayer.Smoke ? density : grade;
            if (value > 0) Record(index, value, buried, (density, grade), contamination);
        }
    }

    private static ReadOnlySpan<T> Chunk<T>(IReadOnlyList<T> values, int offset, int end) where T : unmanaged
    {
        if (values is PublishedPages<T> pages)
        {
            var page = pages.ReadPage(offset);
            return page[..Math.Min(page.Length, end - offset)];
        }
        if (values is PublishedPlane<T> view) return view.Span[offset..end];
        if (values is T[] array) return array.AsSpan(offset, end - offset);
        return default;
    }

    private int Begin(FireGrid grid, int length, int top)
    {
        if (length != grid.CellCount) throw new ArgumentException("Incomplete field.", nameof(length));
        _grid = grid;
        _readings.Clear();
        Peak = 0;
        PeakCellIndex = null;
        FireAboveCutaway = null;
        if (top < 0) return 0;
        int area = grid.Width * grid.Height;
        if (_slots.Length < area) _slots = new int[area];
        else Array.Clear(_slots, 0, area);
        return (Math.Min(top, grid.Depth - 1) + 1) * area;
    }

    private void Record(int index, int value, Func<int, int, int, bool> buried,
        (byte Smoke, byte Contamination) air = default, FieldColumns? markers = null)
    {
        int area = _grid.Width * _grid.Height;
        int column = index % area;
        // Check both column peaks before asking the host about this cell.
        bool updateColumn = CanReplace(column, value);
        bool updateMarker = markers != null && air.Contamination > 0 && markers.CanReplace(column, air.Contamination);
        if (!updateColumn && !updateMarker) return;

        var reading = new Reading(column % _grid.Width, column / _grid.Width, index / area,
            value, air.Smoke, air.Contamination);
        if (buried(reading.X, reading.Y, reading.Z)) return;
        if (updateColumn) Store(index, column, reading);
        if (updateMarker) markers!.Store(index, column, reading with { Value = air.Contamination });
    }

    // Storage order makes the last equal peak the highest exposed one.
    private bool CanReplace(int column, int value)
    {
        int slot = _slots[column] - 1;
        return slot < 0 || _readings[slot].Value <= value;
    }

    private void Store(int index, int column, Reading reading)
    {
        int slot = _slots[column] - 1;
        if (slot < 0)
        {
            _readings.Add(reading);
            _slots[column] = _readings.Count;
        }
        else _readings[slot] = reading;
        if (reading.Value < Peak) return;
        Peak = reading.Value;
        PeakCellIndex = index;
    }
}
