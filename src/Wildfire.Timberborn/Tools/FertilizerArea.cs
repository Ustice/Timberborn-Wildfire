using Timberborn.LevelVisibilitySystem;
using Timberborn.Rendering;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tools;

// Use the same tiled mesh as the tree cutting tool. The layer represents the
// player's instruction, so harvesting a plant or paying a dose never redraws it.
public sealed class FertilizerArea
{
    private readonly AreaTileDrawerFactory _factory;
    private readonly ILevelVisibilityService _levels;
    private AreaTileDrawer? _tiles;
    private IReadOnlyList<int>? _shown;
    private int _top;

    public FertilizerArea(AreaTileDrawerFactory factory, ILevelVisibilityService levels)
    {
        _factory = factory;
        _levels = levels;
    }

    internal void Show(FireGrid? grid, FertilizerOrders orders)
    {
        if (orders.Count == 0 || grid is not { } map)
        {
            Hide();
            return;
        }

        int top = _levels.MaxVisibleLevel;
        if (_top == top && ReferenceEquals(_shown, orders.Cells)) return;
        _tiles ??= CreateTiles();
        _tiles.UpdateArea(VisiblePlots(map, orders, top));
        _tiles.ShowAllTiles();
        _shown = orders.Cells;
        _top = top;
    }

    internal void Hide()
    {
        if (_shown is null) return;
        _tiles!.HideAllTiles();
        _shown = null;
    }

    private AreaTileDrawer CreateTiles()
    {
        var root = new GameObject("Wildfire.Fertilizer");
        var tiles = _factory.Create(new Color(.98f, .62f, .12f, .62f), root);
        // Keep the native drag preview above the maintained area when erasing.
        root.transform.position = Vector3.down * .007f;
        return tiles;
    }

    private static IEnumerable<Vector3Int> VisiblePlots(FireGrid grid, FertilizerOrders orders, int top)
    {
        foreach (int cell in orders.Cells)
        {
            if ((uint)cell >= grid.CellCount) continue;
            var (x, y, z) = grid.FromIndex(cell);
            if (z > top) yield break;
            if (orders.Maintained(cell)) yield return new Vector3Int(x, y, z);
        }
    }
}
