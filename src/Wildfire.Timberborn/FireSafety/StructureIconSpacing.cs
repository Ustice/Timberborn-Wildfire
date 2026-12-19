namespace Wildfire.Timberborn.FireSafety;

// Heat warns about an area. Repairs are individual jobs, so only stacked
// buildings with the same map coordinates share a repair icon.
internal sealed class StructureIconSpacing
{
    private const int Separation = 4;
    private readonly Dictionary<(int X, int Y), (int X, int Y)> _heat = new();
    private readonly HashSet<(int X, int Y)> _repairs = new();

    internal void Clear()
    {
        _heat.Clear();
        _repairs.Clear();
    }

    internal bool TryPlace(int x, int y, bool hot)
    {
        if (!hot) return _repairs.Add((x, y));

        // Heat markers in neighboring buckets can overlap near their boundaries.
        int bx = x / Separation;
        int by = y / Separation;
        for (int i = bx - 1; i <= bx + 1; i++)
        for (int j = by - 1; j <= by + 1; j++)
        {
            if (_heat.TryGetValue((i, j), out var other) &&
                Math.Abs(x - other.X) < Separation && Math.Abs(y - other.Y) < Separation)
                return false;
        }
        _heat.Add((bx, by), (x, y));
        return true;
    }
}
