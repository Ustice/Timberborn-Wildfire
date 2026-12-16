namespace Wildfire.Timberborn.FireSafety;

// Place one floating warning for nearby structures, including stacked floors.
// Keep heat and repair reminders separate. Callers place surviving icons first.
internal sealed class StructureIconSpacing
{
    private const int Separation = 4;
    private readonly Dictionary<(int X, int Y, bool Hot), (int X, int Y)> _markers = new();

    internal void Clear() => _markers.Clear();

    internal bool TryPlace(int x, int y, bool hot)
    {
        // Adjacent buckets also compete near their boundaries. No bucket
        // can hold two markers of the same kind.
        int bx = x / Separation;
        int by = y / Separation;
        for (int i = bx - 1; i <= bx + 1; i++)
        for (int j = by - 1; j <= by + 1; j++)
        {
            if (_markers.TryGetValue((i, j, hot), out var other) &&
                Math.Abs(x - other.X) < Separation && Math.Abs(y - other.Y) < Separation)
                return false;
        }
        _markers.Add((bx, by, hot), (x, y));
        return true;
    }
}
