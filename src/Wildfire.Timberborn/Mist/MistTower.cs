using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Buildings;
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
    private PostEntry _entry = null!;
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
        _entry = _supplies.EntryFor(_post);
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
        _runtime.SmokeControls.Towers.Register(GetComponent<EntityComponent>().EntityId, this);
    }

    public void OnExitFinishedState()
    {
        _runtime.SmokeControls.Towers.Remove(GetComponent<EntityComponent>().EntityId, this);
        Finished = false;
        LastDemand = MistDemand.None;
        RefillBlocked = false;
        RefillObstruction = null;
        _entry.Clear();
        Tank.Disable();
    }

    private bool Online => Tank.Enabled && ResponseWorkplace.PostAvailable(_post);

    public bool Staffed => Online && OperatorInside();

    private bool OperatorInside()
    {
        foreach (var worker in _post.AssignedWorkers)
            if (ResponseWorkplace.OnShiftAt(worker, _post) &&
                ReferenceEquals(worker.GetComponent<Enterer>().CurrentBuilding, _gate)) return true;
        return false;
    }

    // Only the selected panel distinguishes off-duty workers from a return trip.
    // A paused post or an empty job slot already has a native indicator.
    internal Worker? AbsentOperator
    {
        get
        {
            if (!Online || !HasSprayWater || OperatorInside()) return null;
            foreach (var worker in _post.AssignedWorkers)
                if (worker.Employed && ReferenceEquals(worker.Workplace, _post)) return worker;
            return null;
        }
    }

    // Only the operator fills the private tank. Stop counting as soon
    // as this request can be met without spending the district reserve.
    private int Surplus(int limit)
    {
        var stores = GetComponent<DistrictBuilding>()?.District?.GetComponent<DistrictInventoryRegistry>();
        int available = SupplyRoutes.OpenWaterUpTo(stores, Reserve + limit);
        return Math.Max(0, available - Reserve);
    }

    internal bool Holding => Reserve > 0 && Surplus(1) == 0;
    internal bool RefillBlocked { get; private set; }
    internal BlockedApproach? RefillObstruction { get; private set; }
    private bool HasSprayWater => Tank.HasUnreservedStock(WardenEquipment.Bucket);
    internal bool Supplied => Staffed && HasSprayWater;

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
            if (!HasSprayWater) throw new InvalidOperationException("Mist supply changed during a fire step.");
            Tank.TakeExisting(WardenEquipment.Bucket);
        }
        Cloud = next;
    }

    internal BlockedApproach? EntryObstruction => Online ? _entry.Obstruction : null;

    public override Decision Decide(BehaviorAgent agent)
    {
        RefillBlocked = false;
        RefillObstruction = null;
        if (!Online || !ResponseWorkplace.CanFetchSupplies(agent, Tank))
            return _entry.ReleaseToNativeWork();

        // A refill gives the native carrier a job immediately.
        return TryOrderWater(agent)
            ? _entry.ReleaseToNativeWork()
            : _entry.GuardIdleEntry(agent);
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
        RefillBlocked = !_supplies.TryReserve(agent, Tank, new(water, fetch), out var blocked);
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
