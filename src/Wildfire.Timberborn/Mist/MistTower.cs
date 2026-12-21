using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Buildings;
using Timberborn.CharacterNavigation;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.GameDistricts;
using Timberborn.DuplicationSystem;
using Timberborn.TemplateInstantiation;
using Timberborn.WorkSystem;
using Timberborn.BehaviorSystem;
using Timberborn.ResourceCountingSystem;
using Timberborn.Common;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mist;

public sealed record WildfireMistTowerSpec : ComponentSpec;

public sealed class MistTower : WorkplaceBehavior, IAwakableComponent, IFinishedStateListener, IGoodProcessor, IPersistentEntity, IDuplicable<MistTower>
{
    private static readonly ComponentKey Key = new("Wildfire.MistTower");
    private static readonly PropertyKey<int> State = new("Droplets");
    private readonly TimberbornFireRuntime _runtime;
    private readonly SupplyRoutes _supplies;
    private Workplace _post = null!;
    private Enterable _gate = null!;
    private static readonly PropertyKey<int> ReserveKey = new("Reserve");
    internal const int MaxReserve = 200;
    public int Reserve { get; private set; }
    public void SetReserve(int amount) => Reserve = Math.Clamp(amount, 0, MaxReserve);
    public void DuplicateFrom(MistTower source) => SetReserve(source.Reserve);
    public bool Finished { get; private set; }
    public Inventory Tank { get; internal set; } = null!;
    internal MistRange Range { get; private set; } = null!;
    public MistCurtain Cloud { get; private set; }
    public const int Capacity = 4;
    public Inventory Inventory => Tank;
    public ReadOnlyList<GoodAmount> ProcessedGoods { get; } = new List<GoodAmount>().AsReadOnlyList();

    public MistTower(TimberbornFireRuntime runtime, SupplyRoutes supplies) =>
        (_runtime, _supplies) = (runtime, supplies);
    public void Awake()
    {
        _post = GetComponent<Workplace>();
        _gate = GetComponent<Enterable>();
        Range = GetComponent<MistRange>();
    }

    public void Save(IEntitySaver saver)
    {
        var data = saver.GetComponent(Key);
        data.Set(State, Cloud.Packed);
        data.Set(ReserveKey, Reserve);
    }

    public void Load(IEntityLoader loader)
    {
        if (!loader.TryGetComponent(Key, out var data)) return;
        Cloud = data.Has(State) ? new(data.Get(State)) : default;
        SetReserve(data.Has(ReserveKey) ? data.Get(ReserveKey) : 0);
    }

    public void OnEnterFinishedState()
    {
        Finished = true;
        Tank.Enable();
        _runtime.AddTower(this);
    }

    public void OnExitFinishedState()
    {
        _runtime.RemoveTower(this);
        Finished = false;
        LastDemand = MistDemand.None;
        RefillBlocked = false;
        RefillObstruction = null;
        _waiting = null;
        Tank.Disable();
    }

    private bool Online => Tank.Enabled && ResponseWorkplace.PostAvailable(_post);

    public bool Staffed
    {
        get
        {
            if (!Online) return false;
            foreach (var worker in _post.AssignedWorkers)
                if (worker.Employed && ReferenceEquals(worker.Workplace, _post) &&
                    worker.GetComponent<WorkerWorkingHours>().AreWorkingHours &&
                    ReferenceEquals(worker.GetComponent<Enterer>().CurrentBuilding, _gate)) return true;
            return false;
        }
    }

    // Public output is the district's available supply. The tower has a
    // private input so ordinary haulers cannot top it up past the reserve.
    internal int Surplus(int limit)
    {
        var registry = GetComponent<DistrictBuilding>()?.District?.GetComponent<DistrictInventoryRegistry>();
        if (registry is null) return 0;
        int total = 0;
        foreach (var stock in registry.ActiveInventoriesWithStock(WardenEquipment.WaterId))
        {
            // A fire closure can leave water in the public stock index. Counting
            // it would let the operator draw down the last open drinking supply.
            if (!SupplyRoutes.OpenSource(stock, WardenEquipment.WaterId)) continue;
            total += Math.Max(0, stock.UnreservedAmountInStock(WardenEquipment.WaterId));
            if (total >= Reserve + limit) return limit;
        }
        return Math.Max(0, total - Reserve);
    }

    internal bool Holding => Reserve > 0 && Surplus(1) == 0;
    internal bool RefillBlocked { get; private set; }
    internal BlockedApproach? RefillObstruction { get; private set; }
    internal bool Supplied => Staffed && Tank.HasUnreservedStock(WardenEquipment.Bucket);

    // Only the latest strip survey informs the panel. A save restores real
    // stock and paid droplets, never a stale reason for idling.
    internal MistDemand LastDemand { get; set; }
    internal bool CanShowAshWarning => _runtime.FireResponseEnabled && Finished && !Cloud.Active &&
        LastDemand != MistDemand.Spray && Supplied;

    public bool TryLine(out Vector3Int start, out Vector3Int across) =>
        Range.TryLine(out start, out across);

    internal void Commit(MistCurtain next)
    {
        if (!Cloud.Active)
        {
            if (!Tank.HasUnreservedStock(WardenEquipment.Bucket)) throw new InvalidOperationException("Mist supply changed during a fire step.");
            Tank.TakeExisting(WardenEquipment.Bucket);
        }
        Cloud = next;
    }

    private readonly record struct WaitingOperator(Worker Worker, Vector3 Start, long Revision, BlockedApproach Site);
    private WaitingOperator? _waiting;

    // A needs trip or a shift change can interrupt the wait without another
    // workplace decision. Expire the notice after one field update of grace.
    internal BlockedApproach? EntryObstruction =>
        _waiting is { } wait && Online && wait.Worker && wait.Worker.Employed &&
        ReferenceEquals(wait.Worker.Workplace, _post) && wait.Worker.GetComponent<WorkerWorkingHours>().AreWorkingHours &&
        _runtime.FireObservationRevision - wait.Revision <= 1
            ? wait.Site : null;

    // Wait for the next job decision without taking over a walker or a load.
    // Timberborn can offer the same walk more than once per fire step.
    private bool WaitForEntry(BehaviorAgent agent)
    {
        var worker = agent.GetComponent<Worker>();
        if (!_runtime.FireResponseEnabled || !worker || !ReferenceEquals(worker.Workplace, _post) ||
            ReferenceEquals(agent.GetComponent<Enterer>().CurrentBuilding, _gate)) return false;

        var revision = _runtime.FireObservationRevision;
        var start = agent.GetComponent<Navigator>().CurrentAccessOrPosition();
        if (_waiting is { } wait && wait.Revision == revision &&
            ReferenceEquals(wait.Worker, worker) && wait.Start == start) return true;
        if (_supplies.EntryObstruction(start, Tank) is not { } site) return false;
        _waiting = new(worker, start, revision, site);
        return true;
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        RefillBlocked = false;
        RefillObstruction = null;
        if (Online && ResponseWorkplace.CanFetchSupplies(agent, Tank) &&
            !TryOrderWater(agent) && WaitForEntry(agent)) return Decision.ReleaseNextTick();

        // Let native carrying or the workplace's usual walk inside proceed.
        _waiting = null;
        return Decision.ReleaseNow();
    }

    private bool TryOrderWater(BehaviorAgent agent)
    {
        const string water = WardenEquipment.WaterId;
        if (Tank.AmountInStock(water) > 0) return false;
        int missing = Capacity - Tank.ReservedCapacity(water);
        // No refill for a flooded or elevated strip. Deliveries in transit still finish.
        if (missing <= 0 || !Range.CanReachGround) return false;
        int fetch = Surplus(missing);
        if (fetch <= 0) return false;
        RefillBlocked = !_supplies.TryReserve(agent, Tank, water, fetch, out var blocked);
        RefillObstruction = blocked;
        return !RefillBlocked;
    }
}

public sealed class MistTankInitializer : IDedicatedDecoratorInitializer<MistTower, Inventory>
{
    private readonly InventoryInitializerFactory _factory;
    public MistTankInitializer(InventoryInitializerFactory factory) => _factory = factory;
    public void Initialize(MistTower tower, Inventory inventory)
    {
        var init = _factory.Create(inventory, MistTower.Capacity, "Wildfire.MistWater");
        init.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateAsGivable(WardenEquipment.WaterId), MistTower.Capacity));
        init.Initialize();
        tower.Tank = inventory;
    }
}
