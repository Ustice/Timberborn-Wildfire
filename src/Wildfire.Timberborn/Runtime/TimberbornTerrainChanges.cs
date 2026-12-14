using Timberborn.TerrainSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Coalesce native edits between settled reads. Never read game state inside the callback.</summary>
internal sealed class TimberbornTerrainChanges : IDisposable
{
    private readonly ITerrainService _terrain;
    private readonly HashSet<Vector2Int> _pending = new();

    internal TimberbornTerrainChanges(ITerrainService terrain)
    {
        _terrain = terrain;
        _terrain.TerrainHeightChanged += OnChanged;
    }

    private void OnChanged(object? sender, TerrainHeightChangeEventArgs args)
    {
        lock (_pending) _pending.Add(args.Change.Coordinates);
    }

    internal Vector2Int[] Drain()
    {
        lock (_pending)
        {
            if (_pending.Count == 0) return Array.Empty<Vector2Int>();
            var changes = _pending.ToArray();
            _pending.Clear();
            return changes;
        }
    }

    public void Dispose() => _terrain.TerrainHeightChanged -= OnChanged;
}
