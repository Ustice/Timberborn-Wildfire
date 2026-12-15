namespace Wildfire.Core;

/// <summary>One measurement per map column, clipped at an inclusive visible level.</summary>
public sealed class HeatColumns
{
    public readonly record struct Reading(int X, int Y, int Z, int Heat);

    private readonly List<Reading> _readings = new();
    private FireGrid _grid;
    private int[] _slots = Array.Empty<int>();
    public IReadOnlyList<Reading> Readings => _readings;
    public int Peak { get; private set; }
    public int? PeakCellIndex { get; private set; }

    public int HeatAt(int x, int y)
    {
        if (_readings.Count == 0 || (uint)x >= (uint)_grid.Width || (uint)y >= (uint)_grid.Height) return 0;
        int slot = _slots[y * _grid.Width + x];
        return slot == 0 ? 0 : _readings[slot - 1].Heat;
    }

    public void Sample(FireGrid grid, IReadOnlyList<ushort> cells, int top, Func<int, int, int, bool> buried)
    {
        if (cells.Count != grid.CellCount) throw new ArgumentException("Incomplete heat field.", nameof(cells));
        _grid = grid;
        _readings.Clear();
        Peak = 0;
        PeakCellIndex = null;
        if (top < 0) return;
        int area = grid.Width * grid.Height;
        if (_slots.Length < area) _slots = new int[area];
        else Array.Clear(_slots, 0, area);

        // Read the existing field in storage order. Equal readings favor the
        // highest layer. Scratch space grows with the footprint, not the volume.
        int end = (Math.Min(top, grid.Depth - 1) + 1) * area;
        for (int i = 0; i < end; i++)
        {
            int heat = PackedCell.Heat(cells[i]);
            if (heat == 0) continue;
            int column = i % area;
            int slot = _slots[column] - 1;
            if (slot >= 0 && _readings[slot].Heat > heat) continue;
            var reading = new Reading(column % grid.Width, column / grid.Width, i / area, heat);
            if (buried(reading.X, reading.Y, reading.Z)) continue;
            if (slot < 0)
            {
                _readings.Add(reading);
                _slots[column] = _readings.Count;
            }
            else _readings[slot] = reading;
            // Storage order makes the last equal peak the highest exposed one.
            if (heat >= Peak)
            {
                Peak = heat;
                PeakCellIndex = i;
            }
        }
    }
}
