namespace Wildfire.Timberborn.Visuals;

// The plant owns its scorch mark. Native deletion removes it, while saved
// presentation receipts recreate it even if every unit of ash was collected.
internal sealed class ScorchedRoots
{
    private readonly Dictionary<Guid, int> _roots = new();
    private int[]? _cells = Array.Empty<int>();

    internal bool Dirty => _cells is null;
    internal int[] Cells => _cells ??= _roots.Values.Distinct().ToArray();

    internal void Record(Guid owner, int cell)
    {
        if (_roots.TryGetValue(owner, out int before) && before == cell) return;
        _roots[owner] = cell;
        _cells = null;
    }

    internal void Remove(Guid owner)
    {
        if (_roots.Remove(owner)) _cells = null;
    }

    internal void Clear()
    {
        _roots.Clear();
        _cells = Array.Empty<int>();
    }
}
