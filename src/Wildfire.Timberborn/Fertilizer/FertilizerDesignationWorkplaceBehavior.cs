using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.GameDistricts;
using Timberborn.Growing;
using Timberborn.InventorySystem;
using Timberborn.BuildingsNavigation;
using Wildfire.Timberborn.FireBell;
using Timberborn.WorkSystem;
using Timberborn.TimeSystem;
using Timberborn.EntitySystem;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>A marked plant offers one physical trip to its farmer or forester, with a bounded retry interval.</summary>
public sealed class FertilizerDesignationWorkplaceBehavior : WorkplaceBehavior, IAwakableComponent, IUpdatableComponent
{
    private readonly TimberbornFertilizeDesignationService _designations;
    private readonly TimberbornFireRuntime _runtime;
    private readonly IBlockService _blocks;
    private readonly IDayNightCycle _clock;
    private readonly TimberbornAshWorkplaceOrder _order = new();
    private Workplace _workplace = null!;
    private float _nextSearchDay;
    private string? _lastWait;
    public FertilizerDesignationWorkplaceBehavior(TimberbornFertilizeDesignationService designations,
        TimberbornFireRuntime runtime, IBlockService blocks, IDayNightCycle clock) =>
        (_designations, _runtime, _blocks, _clock) = (designations, runtime, blocks, clock);
    public void Awake() => _workplace = GetComponent<Workplace>();
    public void Update()
    {
        // Emergency borrowing owns first refusal while it is armed.
        var emergency = _workplace.GetComponent<BorrowedDutyWorkplaceBehavior>();
        if (emergency?.IsArmed == true) return;
        _order.EnsureFirst(_workplace, this);
    }
    public override Decision Decide(BehaviorAgent agent)
    {
        if (_clock.PartialDayNumber < _nextSearchDay || !_runtime.IsWildfireEnabled() || !_workplace.Enabled ||
            !ReferenceEquals(agent.GetComponent<Worker>().Workplace, _workplace) ||
            _runtime.InitializedGrid is not { } grid ||
            _workplace.GetComponent<DistrictBuilding>()?.District is not { } district)
            return Decision.ReleaseNow();
        _nextSearchDay = _clock.PartialDayNumber + .25f / 24f;
        if (_designations.FertilizeDesignationCount == 0) return Decision.ReleaseNow();
        var executor = agent.GetComponent<FertilizerExecutor>();
        if (executor is null) return Wait("no_executor");
        var sources = new List<Inventory>();
        foreach (var source in district.GetComponent<DistrictInventoryRegistry>().Inventories)
            if (source.Enabled && source.PublicOutput && source.Gives(FertilizerSatchelStock.GoodId) &&
                source.HasUnreservedStock(FertilizerSatchelStock.Unit)) sources.Add(source);
        if (sources.Count == 0) return Wait("no_source_stock");
        var range = _workplace.GetComponent<BuildingTerrainRange>().GetRange();
        string reason = "no_eligible_plant_in_range";
        foreach (int cell in _designations.Orders.Cells)
        {
            if ((uint)cell >= grid.CellCount || !_runtime.CanAcceptFertileAsh(cell)) continue;
            var (x,y,z) = grid.FromIndex(cell);
            if (!range.Contains(new Vector3Int(x,y,z))) continue;
            foreach (var growing in _blocks.GetObjectsWithComponentAt<Growable>(new Vector3Int(x,y,z)))
            {
                if (!growing.GrowthInProgress) continue;
                var plant = growing.GetComponent<BlockObject>();
                if (plant.CoordinatesAtBaseZ != new Vector3Int(x,y,z)) continue;
                foreach (var source in sources)
                {
                    var lease = _designations.Orders.TryClaim(cell);
                    if (lease is null) break;
                    bool launched = false;
                    try
                    {
                        launched = executor.TryLaunch(_workplace, plant, source, 3, lease);
                        if (launched) { _lastWait = null; return agent.GetComponent<FertilizerBehavior>().Own(executor); }
                        reason = executor.AdmissionStatus;
                    }
                    finally { if (!launched) lease.Dispose(); }
                }
            }
        }
        return Wait(reason);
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
