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
using Timberborn.TimeSystem;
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
    private readonly IDayNightCycle _clock;
    public WardenStation(IDayNightCycle clock) => _clock = clock;

    private static readonly List<GoodAmount> NoProcessedGoods = new();
    public ReadOnlyList<GoodAmount> ProcessedGoods => NoProcessedGoods.AsReadOnlyList();
    public Inventory Inventory { get; private set; } = null!;
    public Workplace Workplace { get; private set; } = null!;
    public Accessible Access { get; private set; } = null!;
    private bool _finished;
    public bool Finished => _finished;
    // Native hauling owns this trip, including across a save. Other carriers
    // may also reserve space here without taking the Warden off watch.
    public bool Restocking => Inventory is not null && Workplace.AssignedWorkers.FirstOrDefault()
        ?.GetComponent<GoodReserver>()?.CapacityReservation.Inventory == Inventory;
    private static readonly ComponentKey Key = new("Wildfire.WardenStation");
    private static readonly PropertyKey<int> TargetKey = new("ReserveTarget");
    private static readonly PropertyKey<float> WatchKey = new("WatchUntilDay");
    private float _watchUntilDay;
    public const int WaterCapacity = 20;
    public int ReserveTarget { get; private set; } = 1;

    public void SetReserveTarget(int units) => ReserveTarget = WardenReserve.Target(units);

    public void Save(IEntitySaver saver)
    {
        var data = saver.GetComponent(Key);
        data.Set(TargetKey, ReserveTarget);
        if (_watchUntilDay > _clock.PartialDayNumber) data.Set(WatchKey, _watchUntilDay);
    }

    public void Load(IEntityLoader loader)
    {
        if (!loader.TryGetComponent(Key, out var state)) return;
        SetReserveTarget(state.Has(TargetKey) ? state.Get(TargetKey) : 1);
        _watchUntilDay = state.Has(WatchKey) ? state.Get(WatchKey) : 0;
    }

    internal void OnWaterApplied() => _watchUntilDay = _clock.PartialDayNumber + WardenReserve.WatchDays;

    internal bool Watching => WardenReserve.StayOnWatch(_watchUntilDay, _clock.PartialDayNumber,
        Inventory.HasUnreservedStock(WardenEquipment.Bucket));

    public bool Operational => _finished && ResponseWorkplace.Available(Workplace) && Inventory.Enabled;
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
            // TryLaunch already checked for new fires. Defer only the routine top-up.
            if (missing > 0 && !Watching &&
                !agent.GetComponent<GoodCarrier>().IsCarrying &&
                agent.GetComponent<GoodReserver>().StockReservation.Inventory is null &&
                agent.GetComponent<GoodReserver>().CapacityReservation.Inventory is null &&
                agent.GetComponent<CarrierInventoryFinder>().TryCarryFromAnyInventoryLimited(WardenEquipment.WaterId, Inventory, missing))
                Status = "Fetching reserve water";
            return Decision.ReleaseNow();
        }
        Status = "Responding";
        return agent.GetComponent<WardenBehavior>().Own(executor);
    }
}

internal static class WardenReserve
{
    // One settlement hour from the last committed spray. A mid-day reload
    // can round the native clock back one update (1/768 day on this build).
    internal const float WatchDays = 1f / 24f;
    internal static bool StayOnWatch(float until, float now, bool hasWater) =>
        hasWater && now < until && until <= now + WatchDays + 1f / 768f;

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
        var initializer = _factory.Create(inventory, WardenStation.WaterCapacity, "Wildfire.WardenStation");
        initializer.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateAsGivable(WardenEquipment.WaterId), WardenStation.WaterCapacity));
        initializer.HasPublicInput();
        initializer.Initialize();
        station.InitializeInventory(inventory);
    }
}
