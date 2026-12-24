using Timberborn.BlockSystem;
using Timberborn.Planting;
using Timberborn.SingletonSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Fertilizer;

// Either the plant or its planting area can go first. Read the final native
// state at the input boundary, after any harvest and replant in the same tick.
public sealed class FertilizerCleanup : ILoadableSingleton, IUnloadableSingleton
{
    private readonly PlantingService _planting;
    private readonly IBlockService _blocks;
    private readonly EventBus _events;
    private int[]? _checked;

    public FertilizerCleanup(PlantingService planting, IBlockService blocks, EventBus events)
    {
        _planting = planting;
        _blocks = blocks;
        _events = events;
    }

    public void Load() => _events.Register(this);

    public void Unload()
    {
        _events.Unregister(this);
        _checked = null;
    }

    [OnEvent] public void OnPlanRemoved(PlantingCoordinatesUnsetEvent _) => _checked = null;
    [OnEvent] public void OnBlockRemoved(BlockObjectUnsetEvent _) => _checked = null;

    internal void Prepare(TimberbornFireSystem system, TimberbornAshFieldService field)
    {
        // The ash index publishes a new array on restore or a change of worked plots.
        var plots = field.WorkedSoil;
        if (plots.Length == 0 || ReferenceEquals(plots, _checked)) return;
        var grid = system.RequireInitializedGrid();
        field.QueueClearedPlots(system, system.LastTick ?? 0, cell => InUse(grid, cell));
        _checked = plots;
    }

    private bool InUse(FireGrid grid, int cell)
    {
        var (x, y, z) = grid.FromIndex(cell);
        var tile = new Vector3Int(x, y, z);
        return _planting.IsResourceAt(tile) || _blocks.GetBottomObjectComponentAt<Plantable>(tile);
    }
}
