using Timberborn.BlockSystem;
using Timberborn.Coordinates;
using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>
/// Blocks owns an immutable array of readonly Block values. Its identity, placement and
/// grid completely determine the projection; mutable entity and inventory facts are not cached.
/// </summary>
internal sealed class TimberbornNativeFootprintCache
{
    private readonly Dictionary<Guid, Entry> _entries = new();
    private readonly HashSet<Guid> _retained = new();
    private readonly List<Guid> _removed = new();

    public IReadOnlyList<TimberbornMaterialFootprintSlot> Project(Guid entityId, Blocks blocks, Placement placement, FireGrid grid)
    {
        if (_entries.TryGetValue(entityId, out var entry) && ReferenceEquals(entry.Blocks, blocks) &&
            entry.Placement.Equals(placement) && entry.Grid == grid)
            return entry.Footprint;
        var footprint = TimberbornNativeMaterialFootprint.Project(blocks, placement, grid);
        _entries[entityId] = new(blocks, placement, grid, footprint);
        return footprint;
    }

    public void RetainEntities(IEnumerable<Guid> entityIds)
    {
        // Reuse the capacity of these native-thread scratch buffers. Neither
        // list holds a native reference, and a failed read cannot remove entries.
        _retained.Clear();
        _removed.Clear();
        foreach (var id in entityIds) _retained.Add(id);
        foreach (var id in _entries.Keys)
            if (!_retained.Contains(id)) _removed.Add(id);
        foreach (var id in _removed) _entries.Remove(id);
    }

    private sealed record Entry(Blocks Blocks, Placement Placement, FireGrid Grid,
        IReadOnlyList<TimberbornMaterialFootprintSlot> Footprint);
}
