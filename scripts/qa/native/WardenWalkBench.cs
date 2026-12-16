using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.Carrying;
using Timberborn.Characters;
using Timberborn.CharacterNavigation;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed class WardenWalkBench : IDisposable
{
    private readonly GameObject host = new("Warden");
    private readonly GameObject building = new("Station");
    private readonly WardenStation station = new();
    private readonly WardenExecutor actor;
    private readonly WalkerSpeedManager speed;
    private readonly WalkRig rig;
    private readonly Inventory tank = Empty<Inventory>();
    private readonly Inventory supply = Empty<Inventory>();
    private readonly GoodReserver reserver = Empty<GoodReserver>();
    private readonly int fire = ResponseBoard.Grid.ToIndex(4, 4, 3);
    private readonly FireSafetyField field;
    private readonly List<Vector3> walks = new();
    private static readonly Vector3 Door = new(.5f, 1, 4.5f);
    private static readonly Vector3 Start = new(8.5f, 1, 4.5f);

    private WardenWalkBench(INavigationService navigation, bool loaded)
    {
        var board = new ResponseBoard();
        board.Cells[fire] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        var resources = new NativeResourceCoordinator();
        field = board.Field(resources, navigation);
        actor = new WardenExecutor(field, new WardenTargetSelector(field), resources, null, navigation);
        var workplace = Empty<Workplace>();
        var access = Empty<Accessible>();
        Bind(building, Entity(), workplace, Empty<PausableBuilding>(), station, access, supply, new Inventories());
        Set(access, "_accesses", new List<Vector3> { Door });
        Set(station, "<Access>k__BackingField", access);
        Set(station, "<Workplace>k__BackingField", workplace);
        ConfigureStorage(supply, Goods("Water"), "Water", "Station");
        station.InitializeInventory(supply);
        workplace.EnableComponent();
        station.EnableComponent();
        Set(station, "_finished", true);

        var worker = Empty<Worker>();
        var body = Empty<Character>();
        var mortal = Empty<Mortal>();
        var needs = Empty<NeedManager>();
        var list = Empty<Needs>();
        var gear = new WardenEquipment(resources);
        var manager = Empty<BehaviorManager>();
        var navigator = Empty<Navigator>();
        var walk = new WalkToPositionExecutor(new PositionDestinationFactory(navigation, null));
        host.transform.position = Start;
        rig = WalkRig.Dry(host, out speed, Entity(), actor, worker, body, mortal, manager, tank, gear, new Inventories(),
            needs, navigator, walk, new BorrowedDutyBehavior(resources, null, null), Empty<GoodCarrier>(), reserver);
        Set(worker, "<Workplace>k__BackingField", workplace);
        worker.EnableComponent();
        Set(body, "<Alive>k__BackingField", true);
        Set(mortal, "_character", body);
        Set(list, "_needArray", Array.Empty<Need>());
        Set(needs, "_needs", list);
        ConfigureStorage(tank, Goods("Water"), "Water", "Wildfire.WardenEquipment");
        gear.InitializeInventory(tank);
        gear.Awake();
        (loaded ? tank : supply).GiveProduced(WardenEquipment.Bucket);
        WalkRig.BindFlatTerrain(navigator);
        walk.Awake();
        actor.Awake();
        Set(manager, "_runningExecutor", actor);
        rig.Walker.StartedNewPath += (_, _) => walks.Add(rig.Walker.PathCorners.Last().Position);
    }

    private static EntityComponent Entity()
    {
        var owner = Empty<EntityComponent>();
        Set(owner, "<EntityId>k__BackingField", Guid.NewGuid());
        SetState(owner, "_entityState", "Initialized");
        return owner;
    }

    internal static void Run()
    {
        // Only two ledges are in range. The worker begins on the east,
        // with an empty tank or with water retained from a previous trip.
        var floor = new List<Vector3>();
        for (int x = 0; x <= 8; x++) floor.Add(new(x + .5f, 1, 7.5f));
        for (int z = 4; z < 7; z++)
        {
            floor.Add(new(.5f, 1, z + .5f));
            floor.Add(new(8.5f, 1, z + .5f));
        }
        for (int x = 1; x <= 2; x++)
        {
            floor.Add(Door + Vector3.right * x);
            floor.Add(Start + Vector3.left * x);
        }
        var graph = new TerrainRoutes(new(9, 9, 5));
        using var empty = new WardenWalkBench(graph.Connect(floor), false);
        empty.Spray(Door, new Vector3(2.5f, 1, 4.5f));
        using var loaded = new WardenWalkBench(graph.Connect(floor), true);
        loaded.Spray(new Vector3(6.5f, 1, 4.5f));

        // An east ledge is two tiles away across a gap, ten by land.
        // Reaching the south ledge takes six steps.
        floor.Clear();
        for (int z = 0; z <= 4; z++)
        {
            floor.Add(new(8.5f, 1, z + .5f));
            floor.Add(new(6.5f, 1, z + .5f));
        }
        floor.Add(new(7.5f, 1, .5f));
        floor.Add(new(8.5f, 1, 5.5f));
        for (int x = 4; x <= 8; x++) floor.Add(new(x + .5f, 1, 6.5f));
        using var gap = new WardenWalkBench(graph.Connect(floor), true);
        gap.Spray(new Vector3(4.5f, 1, 6.5f));
    }

    private void Spray(params Vector3[] expected)
    {
        Require(actor.TryLaunch(station), "No Warden launch: " + actor.Status);
        int tick = 0;
        while (actor.Phase != WardenPhase.AwaitingApplication && ++tick < 200)
        {
            Require(!actor.TryPrepareApplication(out _, out _), "Early discharge");
            speed.Tick();
            rig.Walker.Tick();
            Require(actor.Tick(.01f) == ExecutorStatus.Running, "Warden walk cancelled: " + actor.Status);
            rig.Mover.Tick();
            Require(field.SafePosition(host.transform.position) && actor.WearingGear, "Unsafe or unprotected walk");
        }
        Require(walks.SequenceEqual(expected) && field.AtSafeEndpoint(host.transform.position, expected.Last()),
            "Unexpected Warden route: " + string.Join(", ", walks));
        Require(!reserver.HasReservedStock && supply.IsEmpty && tank.AmountInStock("Water") == 1, "Lost water");
        Require(actor.TryPrepareApplication(out var change, out var commit) && change.CellIndex == fire &&
            change.AddWater == 3, "Missing Warden shot");
        commit();
        Require(tank.IsEmpty && actor.SprayNumber == 1 && !actor.TryPrepareApplication(out _, out _), "Double spray");
        Debug.Log($"BENCH Warden approach ticks={tick} stops={string.Join(", ", walks)}");
    }

    public void Dispose()
    {
        actor.DeleteEntity();
        UnityEngine.Object.DestroyImmediate(host);
        UnityEngine.Object.DestroyImmediate(building);
    }
}
