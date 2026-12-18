using Wildfire.Timberborn.FireSafety;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BlueprintSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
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

public sealed class WardenStation : WorkplaceBehavior, IAwakableComponent, IFinishedStateListener, IGoodProcessor, IPersistentEntity
{
    private static readonly List<GoodAmount> NoProcessedGoods = new();
    public ReadOnlyList<GoodAmount> ProcessedGoods => NoProcessedGoods.AsReadOnlyList();
    public Inventory Inventory { get; private set; } = null!;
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

    public void Save(IEntitySaver saver) => saver.GetComponent(Key).Set(TargetKey, ReserveTarget);

    public void Load(IEntityLoader loader) =>
        SetReserveTarget(loader.TryGetComponent(Key, out var state) && state.Has(TargetKey) ? state.Get(TargetKey) : 1);

    public bool Operational => _finished && ResponseWorkplace.PostAvailable(Workplace) && Inventory.Enabled;
    public string Status { get; private set; } = "Waiting for construction";

    public void InitializeInventory(Inventory inventory) => Inventory = inventory;
    public void Awake()
    {
        Workplace = GetComponent<Workplace>();
        // Native buildings have distinct finished-building and construction-site access roles.
        Access = GetComponent<BuildingAccessible>().Accessible;
    }
    public void OnEnterFinishedState() { _finished = true; Inventory.Enable(); }
    public void OnExitFinishedState() { _finished = false; Inventory.Disable(); }

    public override Decision Decide(BehaviorAgent agent)
    {
        if (!Operational || !Inventory.Enabled) return Decision.ReleaseNow();
        var executor = agent.GetComponent<WardenExecutor>();
        if (!executor.TryLaunch(this))
        {
            Status = executor.Status;
            // Only request what is missing. Native carriers own their reservations
            // and can finish a delivery after the player lowers the target.
            int missing = WardenReserve.Missing(ReserveTarget, Inventory.AmountInStock(WardenEquipment.WaterId),
                Inventory.ReservedCapacity(WardenEquipment.WaterId));
            string good = WardenEquipment.WaterId;
            if (missing == 0 && executor.ResponseReason == WardenResponseReason.NoFire)
            {
                good = FoamId;
                missing = FoamCapacity - Inventory.AmountInStock(good) - Inventory.ReservedCapacity(good);
            }
            if (missing > 0 &&
                !agent.GetComponent<GoodCarrier>().IsCarrying &&
                agent.GetComponent<GoodReserver>().StockReservation.Inventory is null &&
                agent.GetComponent<GoodReserver>().CapacityReservation.Inventory is null &&
                agent.GetComponent<CarrierInventoryFinder>().TryCarryFromAnyInventoryLimited(good, Inventory, missing))
                Status = good == FoamId ? "Fetching foam" : "Fetching reserve water";
            return Decision.ReleaseNow();
        }
        Status = "Responding";
        return agent.GetComponent<WardenBehavior>().Own(executor);
    }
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
