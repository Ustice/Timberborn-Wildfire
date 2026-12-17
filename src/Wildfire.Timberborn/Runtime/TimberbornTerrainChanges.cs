using Timberborn.TerrainSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Coalesce native edits between settled reads. Never read game state inside the callback.</summary>
internal sealed class TimberbornTerrainChanges : IDisposable
{
    private readonly ITerrainService _terrain;
    private readonly ChangeInbox<Vector2Int> _pending = new();

    internal TimberbornTerrainChanges(ITerrainService terrain)
    {
        _terrain = terrain;
        _terrain.TerrainHeightChanged += OnChanged;
    }

    private void OnChanged(object? sender, TerrainHeightChangeEventArgs args) =>
        _pending.Notify(args.Change.Coordinates);

    internal Vector2Int[] Drain() => _pending.Drain();

    public void Dispose() => _terrain.TerrainHeightChanged -= OnChanged;
}
