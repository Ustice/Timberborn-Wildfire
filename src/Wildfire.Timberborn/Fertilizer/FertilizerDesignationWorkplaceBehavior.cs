using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.GameDistricts;
using Timberborn.Growing;
using Timberborn.Planting;
using Timberborn.InventorySystem;
using Timberborn.BuildingsNavigation;
using Timberborn.WorkSystem;
using Timberborn.TimeSystem;
using Timberborn.EntitySystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>A marked plant offers one physical trip to its farmer or forester, with a bounded retry interval.</summary>
public sealed class FertilizerDesignationWorkplaceBehavior : WorkplaceBehavior, IAwakableComponent, IUpdatableComponent, IFinishedStateListener
{
    private readonly TimberbornFertilizeDesignationService _designations;
    private readonly TimberbornFireRuntime _runtime;
    private readonly IBlockService _blocks;
    private readonly IDayNightCycle _clock;
    private readonly PlantingService _planting;
    private NativePlanting? _finder;
    private Workplace _workplace = null!;
    private BuildingTerrainRange? _area;
    private FertilizerPlots _plots = null!;
    private float _nextSearchDay;
    private string? _lastWait;
    private readonly List<Inventory> _sources = new();
    public FertilizerDesignationWorkplaceBehavior(TimberbornFertilizeDesignationService designations,
        TimberbornFireRuntime runtime, IBlockService blocks, IDayNightCycle clock, PlantingService planting) =>
        (_designations, _runtime, _blocks, _clock, _planting) = (designations, runtime, blocks, clock, planting);
    public void Awake()
    {
        _workplace = GetComponent<Workplace>();
        _finder = NativePlanting.For(_workplace);
        _plots = new(_designations.Orders);
        _area = GetComponent<BuildingTerrainRange>();
        if (_area is not null) _area.RangeChanged += (_, _) => _plots.Invalidate();
    }

    // Native range changes on completion do not raise RangeChanged.
    public void OnEnterFinishedState() => _plots.Invalidate();
    public void OnExitFinishedState() => _plots.Invalidate();

    internal IReadOnlyList<int> LocalPlots(FireGrid grid) =>
        _area is null ? Array.Empty<int>() : _plots.InRange(grid, _area.GetRange());

    public void Update() => TimberbornWorkplaceBehaviors.PlaceRoutine(_workplace, this, RoutinePosition.First);
    public override Decision Decide(BehaviorAgent agent)
    {
        if (_designations.FertilizeDesignationCount == 0 || _clock.PartialDayNumber < _nextSearchDay ||
            !_runtime.IsWildfireEnabled() || !_workplace.Enabled ||
            !ReferenceEquals(agent.GetComponent<Worker>().Workplace, _workplace) ||
            agent.GetComponent<Planter>().PlantingCoordinates.HasValue ||
            _runtime.InitializedGrid is not { } grid ||
            _workplace.GetComponent<DistrictBuilding>()?.District is not { } district)
            return Decision.ReleaseNow();

        // Bound unsuccessful searches, including workplaces far from any marked field.
        _nextSearchDay = _clock.PartialDayNumber + .25f / 24f;
        var executor = agent.GetComponent<FertilizerExecutor>();
        if (executor is null) return Wait("no_executor");
        var satchel = agent.GetComponent<FertilizerSatchel>();
        var orders = _designations.Orders;

        // Never preempt a different native planting priority or a demolition.
        // After a failed approach, let ordinary sowing proceed on the next turn.
        PlantingTrip? trip = null;
        if (!satchel.Loaded && _finder?.Next(agent.Transform.position) is { } spot)
        {
            var p = spot.Coordinates;
            if (spot.PlantingBlocker || (uint)p.x >= grid.Width || (uint)p.y >= grid.Height || (uint)p.z >= grid.Depth)
                return Decision.ReleaseNow();
            int cell = grid.ToIndex(p.x, p.y, p.z);
            if (!orders.Maintained(cell) || orders.Progress(cell) == FertilizerProgress.Blocked ||
                !_runtime.CanAcceptFertileAsh(cell, 1)) return Decision.ReleaseNow();
            trip = new PlantingTrip(_planting, _finder, spot);
        }

        var plots = trip is null ? LocalPlots(grid) : Array.Empty<int>();
        if (trip is null && plots.Count == 0) return Wait("no_eligible_trip");

        _sources.Clear();
        if (satchel.Loaded)
        {
            // Only this worker can offer an unspent unit after a cancelled trip.
            if (!satchel.AvailableForOrder) return Wait("satchel_unavailable");
            _sources.Add(satchel.Inventory);
        }
        else
        {
            foreach (var source in district.GetComponent<DistrictInventoryRegistry>().Inventories)
                if (FertilizerSatchelStock.Supply(source).Available > 0) _sources.Add(source);
        }
        if (_sources.Count == 0) return Wait("no_source_stock");

        bool launched = trip is null ? VisitGrowingPlant(executor, grid, plots) :
            Launch(executor, grid.ToIndex(trip.Ground.x, trip.Ground.y, trip.Ground.z), null, trip);
        _sources.Clear();
        if (!launched) return Wait("no_eligible_trip");
        _lastWait = null;
        _nextSearchDay = 0;
        return agent.GetComponent<FertilizerBehavior>().Own(executor);
    }

    private bool VisitGrowingPlant(FertilizerExecutor executor, FireGrid grid, IReadOnlyList<int> plots)
    {
        var planter = _workplace.GetComponent<PlanterBuilding>();
        for (int i = 0; i < plots.Count; i++)
        {
            int cell = plots[i];
            if (!_runtime.CanAcceptFertileAsh(cell, _designations.Orders.Limit(cell))) continue;
            var (x, y, z) = grid.FromIndex(cell);
            var position = new Vector3Int(x, y, z);
            var plant = _blocks.GetBottomObjectComponentAt<Plantable>(position);
            if (plant?.GetComponent<Growable>()?.GrowthInProgress != true ||
                plant.GetComponent<PlantableSpec>() is not { } spec || !planter.CanPlant(spec.TemplateName)) continue;
            var block = plant.GetComponent<BlockObject>();
            if (block.CoordinatesAtBaseZ == position && Launch(executor, cell, block, null)) return true;
        }
        return false;
    }

    private bool Launch(FertilizerExecutor executor, int cell, BlockObject? plant, PlantingTrip? trip)
    {
        foreach (var source in _sources)
        {
            var lease = _designations.Orders.TryClaim(cell);
            if (lease is null) return false;
            bool launched = false;
            try
            {
                launched = executor.TryLaunch(_workplace, plant, source, lease.Limit, lease, trip);
                if (launched) return true;
            }
            finally { if (!launched) lease.Dispose(); }
        }
        return false;
    }

    internal PlantingTrip? SavedPlanting(Vector3Int position) =>
        PlantingTrip.Restore(_planting, _finder, position, _workplace.GetComponent<PlanterBuilding>().CanPlant);

    internal bool TryResume(FertilizerExecutor executor, int? savedCell)
    {
        var orders = _designations.Orders;
        if (!_runtime.IsWildfireEnabled() || !_workplace.Enabled || _runtime.InitializedGrid is not { } grid ||
            orders.ResumeCell(savedCell) is not int cell || (uint)cell >= grid.CellCount ||
            !_runtime.CanAcceptFertileAsh(cell, _designations.Orders.Limit(cell))) return false;

        var (x, y, z) = grid.FromIndex(cell);
        var position = new Vector3Int(x, y, z);
        var plant = _blocks.GetBottomObjectComponentAt<Plantable>(position)?.GetComponent<BlockObject>();
        PlantingTrip? sowing = null;
        if (plant is null)
        {
            // An older visit with no destination must never claim a seedbed.
            if (savedCell != cell || !orders.Maintained(cell)) return false;
            sowing = SavedPlanting(position);
            if (sowing is null) return false;
        }
        else if (plant.CoordinatesAtBaseZ != position || plant.GetComponent<Growable>()?.GrowthInProgress != true)
            return false;

        var lease = orders.TryClaim(cell);
        if (lease is null) return false;
        bool accepted = false;
        try { return accepted = executor.ResumeCarried(_workplace, plant, lease, sowing); }
        finally { if (!accepted) lease.Dispose(); }
    }

    private Decision Wait(string reason)
    {
        if (_lastWait != reason)
        {
            _lastWait = reason;
            Debug.Log($"wildfire_fertilizer_wait workplace={GetComponent<EntityComponent>().EntityId:D} reason={reason}");
        }
        return Decision.ReleaseNow();
    }
}
