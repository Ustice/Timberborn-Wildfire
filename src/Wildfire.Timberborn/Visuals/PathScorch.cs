using Wildfire.Core;

namespace Wildfire.Timberborn.Visuals;

internal readonly record struct PathPatch(int Index, ScorchMark Source, bool AbovePath);

// A path covers older stains, including their soft edges. Only heat on
// the path itself puts the stain on top of the native dirt surface.
internal sealed class PathScorch
{
    private readonly FireGrid grid;
    private readonly Func<int, bool> onGround;

    internal PathScorch(FireGrid grid, Func<int, bool> onGround)
    {
        this.grid = grid;
        this.onGround = onGround;
    }

    private readonly Dictionary<int, Guid> _paths = new();
    private readonly HashSet<int> _fresh = new();

    internal bool Set(int index, Guid id, bool present, bool fresh)
    {
        bool same = _paths.TryGetValue(index, out var current) && current == id;
        if (same == present) return false;
        if (present) _paths[index] = id;
        else _paths.Remove(index);
        if (present && fresh) _fresh.Add(index);
        else _fresh.Remove(index);
        return true;
    }

    internal bool Heat(int index) => _fresh.Remove(index);

    internal string? Encode() => _fresh.Count == 0 ? null :
        string.Join(",", _fresh.Select(index => _paths[index]).OrderBy(id => id));

    internal void Restore(string? saved)
    {
        if (string.IsNullOrEmpty(saved) || saved!.Length > 37L * grid.CellCount) return;
        var ids = new HashSet<Guid>();
        foreach (string value in saved.Split(','))
            if (Guid.TryParseExact(value, "D", out var id)) ids.Add(id);
        foreach (var path in _paths)
            if (ids.Contains(path.Value)) _fresh.Add(path.Key);
    }

    internal PathPatch[] Patches(ScorchMark[] marks, IReadOnlyDictionary<int, int> dose)
    {
        if (_paths.Count == 0 || marks.Length == 0) return Array.Empty<PathPatch>();
        List<PathPatch> result = new();
        // Check only the nine same-level cells touched by each 2.25-tile stain.
        foreach (var mark in marks)
        {
            var (x, y, z) = grid.FromIndex(mark.Index);
            for (int j = Math.Max(0, y - 1); j <= Math.Min(grid.Height - 1, y + 1); j++)
            for (int i = Math.Max(0, x - 1); i <= Math.Min(grid.Width - 1, x + 1); i++)
            {
                int cell = grid.ToIndex(i, j, z);
                if (!_paths.ContainsKey(cell) || !onGround(cell)) continue;
                result.Add(new(cell, mark, dose.ContainsKey(cell) && !_fresh.Contains(cell)));
            }
        }
        return result.ToArray();
    }
}
