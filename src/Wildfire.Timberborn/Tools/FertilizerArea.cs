using Timberborn.BlockSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.Planting;
using Timberborn.Rendering;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tools;

// The tile stays on the soil through harvest. Highlight the plant too so a
// mature canopy doesn't hide the instruction. Neither indicates a paid dose.
public sealed class FertilizerArea
{
    private readonly AreaTileDrawerFactory _factory;
    private readonly ILevelVisibilityService _levels;
    private readonly IBlockService _blocks;
    private readonly EventBus _events;
    private readonly Highlighter _plants = new();
    private readonly Dictionary<Vector3Int, Plantable?> _plots = new();
    private readonly HashSet<Vector3Int> _changed = new();
    private AreaTileDrawer? _tiles;
    private IReadOnlyList<int>? _shown;
    private int _top;

    public FertilizerArea(AreaTileDrawerFactory factory, ILevelVisibilityService levels,
        IBlockService blocks, EventBus events)
    {
        _factory = factory;
        _levels = levels;
        _blocks = blocks;
        _events = events;
    }

    internal void Show(FireGrid? grid, FertilizerOrders orders)
    {
        if (orders.Count == 0 || grid is not { } map)
        {
            Hide();
            return;
        }

        int top = _levels.MaxVisibleLevel;
        if (_top == top && ReferenceEquals(_shown, orders.Cells))
        {
            foreach (var plot in _changed) RefreshPlant(plot);
            _changed.Clear();
            return;
        }

        if (_shown is null) _events.Register(this);
        ClearPlants();
        _tiles ??= CreateTiles();
        foreach (var plot in VisiblePlots(map, orders, top)) RefreshPlant(plot);
        _tiles.UpdateArea(_plots.Keys);
        _tiles.ShowAllTiles();
        _shown = orders.Cells;
        _top = top;
    }

    internal void Hide()
    {
        if (_shown is null) return;
        _events.Unregister(this);
        ClearPlants();
        _tiles?.HideAllTiles();
        _shown = null;
    }

    // Read the final occupant on the next input frame. Harvest and replant
    // can change the same plot between frames without changing the tile mesh.
    [OnEvent]
    public void OnSet(BlockObjectSetEvent e) => Changed(e.BlockObject.CoordinatesAtBaseZ);

    [OnEvent]
    public void OnUnset(BlockObjectUnsetEvent e) => Changed(e.BlockObject.CoordinatesAtBaseZ);

    private void Changed(Vector3Int plot)
    {
        if (_plots.ContainsKey(plot)) _changed.Add(plot);
    }

    private void ClearPlants()
    {
        _plants.UnhighlightAllSecondary();
        _plots.Clear();
        _changed.Clear();
    }

    private void RefreshPlant(Vector3Int plot)
    {
        if (_plots.TryGetValue(plot, out var previous) && previous)
            _plants.UnhighlightSecondary(previous!);
        var plant = _blocks.GetBottomObjectComponentAt<Plantable>(plot);
        _plots[plot] = plant;
        if (plant && plant.GetComponent<HighlightableObject>())
            _plants.HighlightSecondary(plant, new Color(1f, .64f, .04f, .82f));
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
