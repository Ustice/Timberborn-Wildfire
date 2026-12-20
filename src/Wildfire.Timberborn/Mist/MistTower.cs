using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Buildings;
using Timberborn.EnterableSystem;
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
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mist;

public sealed record WildfireMistTowerSpec : ComponentSpec;

public sealed class MistTower : WorkplaceBehavior, IAwakableComponent, IFinishedStateListener, IGoodProcessor, IPersistentEntity
{
    private static readonly ComponentKey Key = new("Wildfire.MistTower");
    private static readonly PropertyKey<int> State = new("Droplets");
    private readonly TimberbornFireRuntime _runtime;
    private Workplace _post = null!;
    private Enterable _gate = null!;
    private Accessible _access = null!;
    public Inventory Tank { get; internal set; } = null!;
    public MistCurtain Cloud { get; private set; }
    public const int Capacity = 4;
    public Inventory Inventory => Tank;
    public ReadOnlyList<GoodAmount> ProcessedGoods { get; } = new List<GoodAmount>().AsReadOnlyList();

    public MistTower(TimberbornFireRuntime runtime) => _runtime = runtime;
    public void Awake()
    {
        _post = GetComponent<Workplace>();
        _gate = GetComponent<Enterable>();
        _access = GetComponent<BuildingAccessible>().Accessible;
    }

    public void Save(IEntitySaver saver) => saver.GetComponent(Key).Set(State, Cloud.Packed);
    public void Load(IEntityLoader loader) =>
        Cloud = loader.TryGetComponent(Key, out var data) && data.Has(State) ? new(data.Get(State)) : default;

    public void OnEnterFinishedState()
    {
        Tank.Enable();
        _runtime.AddTower(this);
    }

    public void OnExitFinishedState()
    {
        _runtime.RemoveTower(this);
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

    internal bool Ready => Staffed && Tank.HasUnreservedStock(WardenEquipment.Bucket);

    // Locate the facade from the building's actual door, including rotated placements.
    public bool TryLine(out Vector3Int start, out Vector3Int across)
    {
        start = across = default;
        if (_access.Accesses.Count == 0) return false;
        var point = _access.Accesses[0];
        var door = new Vector3Int(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.z), Mathf.RoundToInt(point.y));
        foreach (var p in TimberbornEntityComponentCells.OccupiedCoordinates(GetComponent<BlockObject>()))
        {
            var outward = door - p;
            if (outward.z != 0 || outward.sqrMagnitude != 1) continue;
            across = new Vector3Int(-outward.y, outward.x, 0);
            start = door - across * 2;
            return true;
        }
        return false;
    }

    internal void Commit(MistCurtain next)
    {
        if (!Cloud.Active)
        {
            if (!Ready) throw new InvalidOperationException("Mist supply changed during a fire step.");
            Tank.TakeExisting(WardenEquipment.Bucket);
        }
        Cloud = next;
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        // Use normal carrier reservations. A beaver out fetching water cannot spray.
        const string water = WardenEquipment.WaterId;
        if (Online && Tank.AmountInStock(water) == 0 && !agent.GetComponent<GoodCarrier>().IsCarrying &&
            agent.GetComponent<GoodReserver>().StockReservation.Inventory is null &&
            agent.GetComponent<GoodReserver>().CapacityReservation.Inventory is null)
        {
            int missing = Capacity - Tank.ReservedCapacity(water);
            if (missing > 0) agent.GetComponent<CarrierInventoryFinder>().TryCarryFromAnyInventoryLimited(water, Tank, missing);
        }
        return Decision.ReleaseNow();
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
        init.HasPublicInput();
        init.Initialize();
        tower.Tank = inventory;
    }
}
