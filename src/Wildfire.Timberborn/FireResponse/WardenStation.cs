using Wildfire.Timberborn.FireSafety;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BlueprintSystem;
using Timberborn.EntitySystem;
using Timberborn.DuplicationSystem;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.Hauling;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.TemplateInstantiation;
using Timberborn.WorkSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.ResourceCountingSystem;
using Timberborn.Common;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;

namespace Wildfire.Timberborn.FireResponse;

public sealed record WildfireWardenStationSpec : ComponentSpec;

public sealed class WardenStation : WorkplaceBehavior, IAwakableComponent, IFinishedStateListener, IGoodProcessor,
    IPersistentEntity, IDuplicable<WardenStation>, IHaulBehaviorProvider
{
    private static readonly List<GoodAmount> NoProcessedGoods = new();
    public ReadOnlyList<GoodAmount> ProcessedGoods => NoProcessedGoods.AsReadOnlyList();
    public Inventory Inventory { get; private set; } = null!;
    private readonly SupplyRoutes _supplies;
    private PostEntry _entry = null!;
    internal BlockedApproach? EntryObstruction => Operational ? _entry.Obstruction : null;
    public WardenStation(SupplyRoutes supplies) => _supplies = supplies;
    internal BlockedApproach? WaterObstruction { get; private set; }
    internal BlockedApproach? Obstruction { get; set; }
    public Workplace Workplace { get; private set; } = null!;
    public Accessible Access { get; private set; } = null!;
    private bool _finished;
    public bool Finished => _finished;
    // Native hauling owns this trip, including across a save. Other carriers
    // may also reserve space here without taking the Warden off watch.
    internal string? IncomingSupply
    {
        get
        {
            var reserver = Workplace.AssignedWorkers.FirstOrDefault()?.GetComponent<GoodReserver>();
            if (reserver is null || Inventory is null) return null;
            var reservation = reserver.CapacityReservation;
            return reservation.Inventory == Inventory ? reservation.GoodAmount.GoodId : null;
        }
    }
    // New assignments follow the worker's own hours. Ongoing trips may
    // finish after the shift, including across a save.
    internal Worker? WardenOnShift
    {
        get
        {
            foreach (var worker in Workplace.AssignedWorkers)
                if (ResponseWorkplace.OnShiftAt(worker, Workplace)) return worker;
            return null;
        }
    }

    public bool Restocking => IncomingSupply is not null;
    private static readonly ComponentKey Key = new("Wildfire.WardenStation");
    private static readonly PropertyKey<int> TargetKey = new("ReserveTarget");
    public const int WaterCapacity = 20;
    public const int FoamCapacity = 4;
    public const string FoamId = "WildfireFoam";
    public int ReserveTarget { get; private set; } = 1;

    public void SetReserveTarget(int units) => ReserveTarget = WardenReserve.Target(units);

    public void DuplicateFrom(WardenStation source) => SetReserveTarget(source.ReserveTarget);

    public void Save(IEntitySaver saver) => saver.GetComponent(Key).Set(TargetKey, ReserveTarget);

    public void Load(IEntityLoader loader) =>
        SetReserveTarget(loader.TryGetComponent(Key, out var state) && state.Has(TargetKey) ? state.Get(TargetKey) : 1);

    public bool Operational => _finished && ResponseWorkplace.PostAvailable(Workplace) && Inventory.Enabled;
    public string Status { get; private set; } = "Waiting for construction";

    public void InitializeInventory(Inventory inventory) => Inventory = inventory;
    public void Awake()
    {
        Workplace = GetComponent<Workplace>();
        _entry = _supplies.EntryFor(Workplace);
        // Native buildings have distinct finished-building and construction-site access roles.
        Access = GetComponent<BuildingAccessible>().Accessible;
    }
    public void OnEnterFinishedState() { _finished = true; Inventory.Enable(); }
    public void OnExitFinishedState() { _finished = false; _entry.Clear(); Inventory.Disable(); }

    // Native HaulCandidate applies the player's priority and district rules.
    // Public input alone lets a carrier deliver, but never offers the job.
    public void GetWeightedBehaviors(IList<WeightedBehavior> jobs)
    {
        if (!Operational || !Inventory.GetComponent<IInventoryValidator>().ValidInventory) return;
        var order = NextOrder(allowFoam: true);
        if (order.Missing > 0) jobs.Add(new WeightedBehavior(order.Weight, this));
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        if (!Operational) return Decision.ReleaseNow();
        return agent.GetComponent<Worker>().Workplace == Workplace
            ? DecideWardenDuty(agent)
            : HaulSupplies(agent);
    }

    private Decision DecideWardenDuty(BehaviorAgent agent)
    {
        WaterObstruction = null;
        var executor = agent.GetComponent<WardenExecutor>();
        if (executor.TryLaunch(this))
        {
            _entry.Clear();
            Status = "Responding";
            return agent.GetComponent<WardenBehavior>().Own(executor);
        }

        Status = executor.Status;
        if (!ResponseWorkplace.CanFetchSupplies(agent, Inventory))
            return _entry.ReleaseToNativeWork();

        // Only a quiet watch lets the Warden leave for foam. A blocked
        // fire still calls for water, even when there's no safe shot yet.
        bool allowFoam = executor.ResponseReason == WardenResponseReason.NoFire;
        var (good, blockedWater) = ReserveSupply(agent, allowFoam);
        WaterObstruction = blockedWater;
        if (good is null) return _entry.GuardIdleEntry(agent);

        _entry.Clear();
        Status = good == FoamId ? "Fetching foam" : "Fetching reserve water";
        return Decision.ReleaseNextTick();
    }

    // A district hauler has its own routes and cannot change the Warden's
    // status, obstruction or plans to enter the station.
    private Decision HaulSupplies(BehaviorAgent agent) =>
        ResponseWorkplace.CanFetchSupplies(agent, Inventory) &&
        ReserveSupply(agent, allowFoam: true).Good is not null
            ? Decision.ReleaseNextTick()
            : Decision.ReleaseNow();

    private (string? Good, BlockedApproach? BlockedWater) ReserveSupply(BehaviorAgent agent, bool allowFoam)
    {
        // Another carrier may have claimed the last space since the offer.
        var order = NextOrder(allowFoam);
        if (TryReserve(agent, order, out var blocked)) return (order.Good, null);
        if (order.Good == FoamId) return (null, null);

        // A successful foam trip does not clear the warning about water.
        if (order.FoamFallback && TryReserve(agent, FoamOrder(), out _))
            return (FoamId, blocked);
        return (null, blocked);
    }

    private bool TryReserve(BehaviorAgent agent, WardenOrder order, out BlockedApproach? blocked)
    {
        blocked = null;
        return order.Missing > 0 &&
            _supplies.TryReserve(agent, Inventory, order.Good, order.Missing, out blocked);
    }

    private WardenOrder NextOrder(bool allowFoam)
    {
        var water = Order(WardenEquipment.WaterId, ReserveTarget);
        if (!allowFoam) return water;

        // A fully booked target frees the next carrier for foam. Until
        // then, the first tank must reach the post before foam can help.
        if (water.Missing == 0) return FoamOrder();
        if (water.Stored == 0) return water;

        // Only check district stock when we can already spray and still
        // want more water. A carrier checks the route when it takes the job.
        var stores = GetComponent<DistrictBuilding>()?.District?.GetComponent<DistrictInventoryRegistry>();
        return stores?.ActiveInventoriesWithStock(water.Good).Count == 0
            ? FoamOrder()
            : water with { FoamFallback = true };
    }

    private WardenOrder FoamOrder() => Order(FoamId, FoamCapacity);

    private WardenOrder Order(string good, int target) =>
        new(good, target, Inventory.AmountInStock(good), Inventory.ReservedCapacity(good));
}

internal readonly record struct WardenOrder(string Good, int Target, int Stored, int Incoming)
{
    internal int Missing => WardenReserve.Missing(Target, Stored, Incoming);
    internal float Weight => (float)Missing / Target;
    internal bool FoamFallback { get; init; } = false;
}

internal static class WardenReserve
{
    internal static int Target(int units) => Math.Clamp(units, 1, WardenStation.WaterCapacity);

    internal static int Missing(int target, int stored, int incoming) =>
        Math.Max(0, Target(target) - stored - incoming);
}

public sealed class WardenStationInventoryInitializer : IDedicatedDecoratorInitializer<WardenStation, Inventory>
{
    private readonly InventoryInitializerFactory _factory;
    public WardenStationInventoryInitializer(InventoryInitializerFactory factory) => _factory = factory;
    public void Initialize(WardenStation station, Inventory inventory)
    {
        var initializer = _factory.Create(inventory, WardenStation.WaterCapacity + WardenStation.FoamCapacity, "Wildfire.WardenStation");
        initializer.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateAsGivable(WardenEquipment.WaterId), WardenStation.WaterCapacity));
        initializer.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateAsGivable(WardenStation.FoamId), WardenStation.FoamCapacity));
        initializer.HasPublicInput();
        initializer.Initialize();
        station.InitializeInventory(inventory);
    }
}
