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
    private FertilizerOrders Orders => _designations.Orders;

    public void Awake()
    {
        _workplace = GetComponent<Workplace>();
        _finder = NativePlanting.For(_workplace);
        _plots = new(Orders);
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
        if (Orders.Count == 0 || _clock.PartialDayNumber < _nextSearchDay ||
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

        // If the game picked a seedbed, either accompany that job or yield it.
        // A visit to a different plant must never displace ordinary sowing.
        FertilizerSite? sowing = null;
        if (!satchel.Loaded && _finder?.Next(agent.Transform.position) is { } spot)
        {
            sowing = PairWithPlanting(_finder, spot, grid);
            if (sowing is null) return Decision.ReleaseNow();
        }

        var plots = sowing is null ? LocalPlots(grid) : Array.Empty<int>();
        if (sowing is null && plots.Count == 0) return Wait("no_eligible_trip");

        bool launched;
        try
        {
            if (!TryFindSources(satchel, district, out var reason)) return Wait(reason);
            launched = sowing is { } seedbed
                ? Launch(executor, seedbed)
                : VisitGrowingPlant(executor, grid, plots);
        }
        finally { _sources.Clear(); }

        if (!launched) return Wait("no_eligible_trip");
        _lastWait = null;
        _nextSearchDay = 0;
        return agent.GetComponent<FertilizerBehavior>().Own(executor);
    }

    private FertilizerSite? PairWithPlanting(NativePlanting finder, PlantingSpot spot, FireGrid grid)
    {
        var p = spot.Coordinates;
        if (spot.PlantingBlocker || (uint)p.x >= grid.Width || (uint)p.y >= grid.Height || (uint)p.z >= grid.Depth)
            return null;
        int cell = grid.ToIndex(p.x, p.y, p.z);
        return Orders.MayPairWithPlanting(cell) && _runtime.CanAcceptFertileAsh(cell, 1)
            ? new FertilizerSite(cell, new PlantingTrip(_planting, finder, spot)) : null;
    }

    // Check again after native plot selection. A cancelled trip leaves a
    // dose that only its carrier can spend, even if district stock is empty.
    private bool TryFindSources(FertilizerSatchel satchel, DistrictCenter district, out string reason)
    {
        _sources.Clear();
        if (satchel.Loaded)
        {
            reason = "satchel_unavailable";
            if (!satchel.AvailableForOrder) return false;
            _sources.Add(satchel.Inventory);
            return true;
        }

        reason = "no_source_stock";
        foreach (var source in district.GetComponent<DistrictInventoryRegistry>().Inventories)
            if (FertilizerStorage.Supply(source).Available > 0) _sources.Add(source);
        return _sources.Count != 0;
    }

    private bool VisitGrowingPlant(FertilizerExecutor executor, FireGrid grid, IReadOnlyList<int> plots)
    {
        var planter = _workplace.GetComponent<PlanterBuilding>();
        for (int i = 0; i < plots.Count; i++)
        {
            int cell = plots[i];
            if (!_runtime.CanAcceptFertileAsh(cell, Orders.Limit(cell))) continue;
            var (x, y, z) = grid.FromIndex(cell);
            var position = new Vector3Int(x, y, z);
            var plant = _blocks.GetBottomObjectComponentAt<Plantable>(position);
            if (plant?.GetComponent<Growable>()?.GrowthInProgress != true ||
                plant.GetComponent<PlantableSpec>() is not { } spec || !planter.CanPlant(spec.TemplateName)) continue;
            var block = plant.GetComponent<BlockObject>();
            if (block.CoordinatesAtBaseZ == position && Launch(executor, new FertilizerSite(cell, block))) return true;
        }
        return false;
    }

    private bool Launch(FertilizerExecutor executor, FertilizerSite site)
    {
        foreach (var source in _sources)
        {
            var lease = Orders.TryClaim(site.Cell);
            if (lease is null) return false;
            bool launched = false;
            try
            {
                launched = executor.TryLaunch(_workplace, site, source, lease);
                if (launched) return true;
            }
            finally { if (!launched) lease.Dispose(); }
        }
        return false;
    }

    internal PlantingTrip? RestorePlanting(FertilizerOrders.SavedDestination destination, Vector3Int size)
    {
        destination.Bind(Orders);
        var grid = new FireGrid(size.x, size.y, size.z);
        int cell = destination.Cell;
        if ((uint)cell >= grid.CellCount) return null;
        var (x, y, z) = grid.FromIndex(cell);
        return SavedPlanting(new Vector3Int(x, y, z));
    }

    private PlantingTrip? SavedPlanting(Vector3Int position) =>
        PlantingTrip.Restore(_planting, _finder, position, _workplace.GetComponent<PlanterBuilding>().CanPlant);

    internal bool TryResume(FertilizerExecutor executor, int? savedCell)
    {
        if (!_runtime.IsWildfireEnabled() || !_workplace.Enabled || _runtime.InitializedGrid is not { } grid ||
            Orders.ResumeCell(savedCell) is not int cell || (uint)cell >= grid.CellCount ||
            !_runtime.CanAcceptFertileAsh(cell, Orders.Limit(cell))) return false;

        if (RestoredSite(grid, cell, savedCell) is not { } site) return false;
        var lease = Orders.TryClaim(site.Cell);
        if (lease is null) return false;
        bool accepted = false;
        try { return accepted = executor.ResumeCarried(_workplace, site, lease); }
        finally { if (!accepted) lease.Dispose(); }
    }

    private FertilizerSite? RestoredSite(FireGrid grid, int cell, int? savedCell)
    {
        var (x, y, z) = grid.FromIndex(cell);
        var position = new Vector3Int(x, y, z);
        var plant = _blocks.GetBottomObjectComponentAt<Plantable>(position)?.GetComponent<BlockObject>();
        if (plant is not null)
            return plant.CoordinatesAtBaseZ == position && plant.GetComponent<Growable>()?.GrowthInProgress == true
                ? new FertilizerSite(cell, plant) : null;

        // An older visit with no destination must never claim a seedbed.
        if (savedCell != cell || !Orders.Maintained(cell)) return null;
        return SavedPlanting(position) is { } sowing ? new FertilizerSite(cell, sowing) : null;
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
