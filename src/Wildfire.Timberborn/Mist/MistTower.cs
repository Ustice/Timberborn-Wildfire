using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlockingSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Buildings;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.GameDistricts;
using Timberborn.DuplicationSystem;
using Timberborn.BuildingsNavigation;
using Timberborn.TemplateInstantiation;
using Timberborn.WorkSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.CharacterNavigation;
using Timberborn.Navigation;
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
    private readonly FireSafetyField _field;
    private readonly CarryAmountCalculator _amount;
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

    public MistTower(TimberbornFireRuntime runtime, FireSafetyField field, CarryAmountCalculator amount) =>
        (_runtime, _field, _amount) = (runtime, field, amount);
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
            if (!OpenSource(stock)) continue;
            total += Math.Max(0, stock.UnreservedAmountInStock(WardenEquipment.WaterId));
            if (total >= Reserve + limit) return limit;
        }
        return Math.Max(0, total - Reserve);
    }

    private static bool OpenSource(Inventory stock) => stock.Enabled && stock.PublicOutput &&
        stock.Gives(WardenEquipment.WaterId) && stock.GetComponent<BlockableObject>() is { IsUnblocked: true };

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

    public override Decision Decide(BehaviorAgent agent)
    {
        // Use normal carrier reservations. A beaver out fetching water cannot spray.
        const string water = WardenEquipment.WaterId;
        RefillBlocked = false;
        RefillObstruction = null;
        if (Online && Tank.AmountInStock(water) == 0 && ResponseWorkplace.CanFetchSupplies(agent, Tank))
        {
            int missing = Capacity - Tank.ReservedCapacity(water);
            // Don't survey district stock or send a carrier if the entire
            // strip is flooded or elevated. Deliveries in transit still finish.
            int fetch = missing > 0 && Range.CanReachGround ? Surplus(missing) : 0;
            if (fetch > 0) RefillBlocked = !TryRefill(agent, fetch);
        }
        return Decision.ReleaseNow();
    }

    private bool TryRefill(BehaviorAgent agent, int limit)
    {
        const string water = WardenEquipment.WaterId;
        var access = Tank.GetEnabledComponent<Accessible>();
        var district = GetComponent<DistrictBuilding>().District;
        if (!access || !district) return false;
        var picker = district.GetComponent<DistrictInventoryPicker>();
        var start = agent.GetComponent<Navigator>().CurrentAccessOrPosition();
        WalkPoint? rejected = null;
        bool Safe(Inventory stock)
        {
            if (stock.GetEnabledComponent<Accessible>() is not { } from) return false;
            if (_field.SafeSupplyTrip(start, from, access, out var obstruction)) return true;
            rejected ??= obstruction;
            return false;
        }

        // Keep the ordinary case to one round trip. Only check other
        // sources if the closest one would lead the operator into danger.
        if (!_field.SafePosition(start)) return false;
        var nearest = picker.ClosestInventoryWithStock(access, water, OpenSource);
        if (!nearest) return false;
        var source = Safe(nearest) ? nearest : picker.ClosestInventoryWithStock(access, water,
            stock => stock != nearest && OpenSource(stock) && Safe(stock));
        if (!source)
        {
            // Keep one example only if no other source worked. Never run
            // another path search or save an old hazard in the panel.
            if (rejected is { } foot) RefillObstruction = new(null, foot);
            return false;
        }

        // Native limited carrying has no source filter. Match its exact
        // reservation so neither later stock changes nor lifting capacity
        // can draw water below the district reserve.
        var capacity = agent.GetComponent<GoodCarrier>().LiftingCapacity;
        var load = _amount.AmountToCarry(capacity, water, Tank, source);
        if (load.Amount <= 0) return false;
        var amount = new GoodAmount(water, Math.Min(limit, load.Amount));
        var reserver = agent.GetComponent<GoodReserver>();
        reserver.ReserveExactStockAmount(source, amount);
        reserver.ReserveCapacity(Tank, amount);
        return true;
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
