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
                if (worker.Employed && ReferenceEquals(worker.Workplace, Workplace) &&
                    worker.GetComponent<WorkerWorkingHours>().AreWorkingHours) return worker;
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
        // A district hauler can take a supply job, never the Warden's watch.
        bool onWatch = agent.GetComponent<Worker>().Workplace == Workplace;
        bool allowFoam = true;
        if (onWatch)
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
            allowFoam = executor.ResponseReason == WardenResponseReason.NoFire;
        }

        if (ResponseWorkplace.CanFetchSupplies(agent, Inventory))
        {
            if (TryOrderSupplies(agent, onWatch, allowFoam))
            {
                if (onWatch) _entry.Clear();
                return Decision.ReleaseNextTick();
            }
            if (onWatch) return _entry.WaitOrEnter(agent);
        }

        if (onWatch) _entry.Clear();
        return Decision.ReleaseNow();
    }

    private bool TryOrderSupplies(BehaviorAgent agent, bool onWatch, bool allowFoam)
    {
        // Another carrier may already have reserved the last space.
        var order = NextOrder(allowFoam);
        if (order.Missing <= 0) return false;
        if (!_supplies.TryReserve(agent, Inventory, order.Good, order.Missing, out var blocked))
        {
            if (onWatch && order.Good == WardenEquipment.WaterId) WaterObstruction = blocked;
            // The district can list water that this carrier cannot safely reach.
            // A failed reservation leaves the carrier free for one alternate trip.
            if (!order.CanFetchFoamInstead(allowFoam)) return false;
            order = Order(FoamId, FoamCapacity);
            if (order.Missing <= 0 || !_supplies.TryReserve(agent, Inventory, FoamId, order.Missing, out _))
                return false;
        }

        if (onWatch) Status = order.Good == FoamId ? "Fetching foam" : "Fetching reserve water";
        return true;
    }

    private WardenOrder NextOrder(bool allowFoam)
    {
        var water = Order(WardenEquipment.WaterId, ReserveTarget);
        if (!allowFoam) return water;
        if (water.Missing > 0)
        {
            // Keep the first tank ahead of foam. Once a spray is possible, a
            // dry district shouldn't strand cartridges behind the water target.
            if (water.Stored == 0) return water;
            var stores = GetComponent<DistrictBuilding>()?.District?.GetComponent<DistrictInventoryRegistry>();
            if (stores is null || stores.ActiveInventoriesWithStock(water.Good).Count > 0) return water;
        }
        return Order(FoamId, FoamCapacity);
    }

    private WardenOrder Order(string good, int target) =>
        new(good, target, Inventory.AmountInStock(good), Inventory.ReservedCapacity(good));
}

internal readonly record struct WardenOrder(string Good, int Target, int Stored, int Incoming)
{
    internal int Missing => WardenReserve.Missing(Target, Stored, Incoming);
    internal float Weight => (float)Missing / Target;
    internal bool CanFetchFoamInstead(bool allowFoam) =>
        allowFoam && Good == WardenEquipment.WaterId && Stored > 0;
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
