using Timberborn.Goods;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Timberborn.Persistence;
using Timberborn.TemplateSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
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

internal sealed partial class WardenWalkBench : IDisposable
{
    private readonly GameObject host = new("Warden");
    private readonly GameObject building = new("Station");
    private readonly WardenStation station = new(null);
    private readonly WardenExecutor actor;
    private readonly WalkerSpeedManager speed;
    private readonly WalkRig rig;
    private readonly Inventory tank = Empty<Inventory>();
    private readonly Inventory supply = Empty<Inventory>();
    private readonly GoodReserver reserver = Empty<GoodReserver>();
    private readonly Need need = Empty<Need>();
    private readonly int fire;
    private readonly NativeResourceCoordinator resources = new();
    private readonly ResponseBoard board = new();
    private readonly FireSafetyField field;
    private readonly List<Vector3> walks = new();
    private static readonly Vector3 Door = new(.5f, 1, 4.5f);
    private static readonly Vector3 Start = new(8.5f, 1, 4.5f);

    private readonly EntityComponent owner, post;
    private static readonly ComponentKey Location = new("Bench");
    private static readonly PropertyKey<Vector3> Position = new("Position");

    private WardenWalkBench(INavigationService navigation, bool loaded, SerializedWorld saved = null, bool crossing = false)
    {
        fire = ResponseBoard.Grid.ToIndex(crossing ? 8 : 4, 4, 3);
        board.Cells[fire] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        var registry = new EntityRegistry();
        var references = new ReferenceSerializer(registry);
        var amount = new GoodAmountSerializer(new SerializedGoodValueSerializer(Goods("Water")));
        Set(reserver, "_goodReservationValueSerializer", new GoodReservationValueSerializer(amount, references));
        var beaver = saved?.Entities().Single(e => e.TemplateName == "Worker");
        var buildingState = saved?.Entities().Single(e => e.TemplateName == "Post");
        owner = Entity(beaver);
        post = Entity(buildingState);
        field = board.Field(resources, navigation);
        actor = new WardenExecutor(field, new WardenTargetSelector(field), resources, references);
        var workplace = Empty<Workplace>();
        var access = Empty<Accessible>();
        Bind(building, post, new TemplateSpec { TemplateName = "Post" }, workplace, new global::Timberborn.BlockingSystem.BlockableObject(), Empty<PausableBuilding>(), station, access, supply, new Inventories());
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
        host.transform.position = crossing ? (loaded ? Door : Door + Vector3.back) : Start;
        rig = WalkRig.Dry(host, out speed, owner, new TemplateSpec { TemplateName = "Worker" }, actor, worker, body, mortal, manager, tank, gear, new Inventories(),
            needs, navigator, walk, new BorrowedDutyBehavior(resources, references, BucketWalkBench.Clock()),
            new BorrowedDutyExecutor(field, resources, references, navigation, new FireBellRoster()), Empty<GoodCarrier>(), reserver);
        Set(worker, "<Workplace>k__BackingField", workplace);
        worker.EnableComponent();
        Set(body, "<Alive>k__BackingField", true);
        Set(mortal, "_character", body);
        Set(list, "_needArray", new[] { need });
        Set(needs, "_needs", list);
        ConfigureStorage(tank, Goods("Water"), "Water", "Wildfire.WardenEquipment");
        gear.InitializeInventory(tank);
        gear.Awake();
        registry.AddEntity(post);
        registry.AddEntity(owner);
        WalkRig.BindFlatTerrain(navigator);
        walk.Awake();
        actor.Awake();
        Set(manager, "_runningExecutor", actor);
        if (saved == null) (loaded ? tank : supply).GiveProduced(WardenEquipment.Bucket);
        else
        {
            var read = new EntityLoader(beaver);
            host.transform.position = read.GetComponent(Location).Get(Position);
            supply.Load(new EntityLoader(buildingState));
            tank.Load(read);
            reserver.Load(read);
            actor.Load(read);
            reserver.PostLoadEntity();
            actor.PostInitializeEntity();
        }
        rig.Walker.StartedNewPath += (_, _) => walks.Add(rig.Walker.PathCorners.Last().Position);
    }

    private void Save(string directory, string prefix = "warden")
    {
        var worker = new SerializedEntity(owner.EntityId, "Worker");
        var depot = new SerializedEntity(post.EntityId, "Post");
        var write = new EntitySaver(worker);
        write.GetComponent(Location).Set(Position, host.transform.position);
        supply.Save(new EntitySaver(depot));
        tank.Save(write);
        reserver.Save(write);
        actor.Save(write);
        WriteWorld(Path.Combine(directory, $"{prefix}-{actor.Phase}.json"), worker, depot);
    }

    private static EntityComponent Entity(SerializedEntity saved)
    {
        var owner = Empty<EntityComponent>();
        Set(owner, "<EntityId>k__BackingField", saved?.Id ?? Guid.NewGuid());
        SetState(owner, "_entityState", "Initialized");
        return owner;
    }

    internal static void Run(string phase, string directory)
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
        Crossings(graph, phase, directory);
        if (phase != "save")
        {
            foreach (var step in phase == "load" ? new[] { WardenPhase.Fetching, WardenPhase.Approaching } :
                new[] { WardenPhase.AwaitingApplication, WardenPhase.Returning })
            {
                var save = ReadWorld(Path.Combine(directory, $"warden-{step}.json"));
                using var run = new WardenWalkBench(graph.Connect(floor), false, save);
                run.Resume(step);
                if (step == WardenPhase.Fetching)
                    CheckRefillClaims(() => new WardenWalkBench(graph.Connect(floor), false, save));
                if (step == WardenPhase.Returning)
                {
                    using var interrupted = new WardenWalkBench(graph.Connect(floor), false, save);
                    interrupted.InterruptAndRefill();
                    continue;
                }
                using var recalled = new WardenWalkBench(graph.Connect(floor), false, save);
                recalled.Recall();

                using var other = new WardenWalkBench(graph.Connect(floor), false);
                using var transferred = new WardenWalkBench(graph.Connect(floor), false, save);
                transferred.TransferTo(other.station);
                transferred.CheckRecall();
                Require(other.supply.UnreservedAmountInStock("Water") == 1, "Transfer changed the new station's water");
            }
            return;
        }
        // Remove the bridge. Each ledge still has a safe shot, but the
        // worker on the east bank cannot refill at the western station.
        SplitBanks(graph.Connect(floor.Where(p => p.z < 7)));
        using var empty = new WardenWalkBench(graph.Connect(floor), false);
        empty.CheckSupplyBookings();
        empty.RecordTrip(directory);
        using (var back = new WardenWalkBench(graph.Connect(floor), true)) back.SmokeAtDoor();
        using (var fetch = new WardenWalkBench(graph.Connect(floor), false)) fetch.SmokeAtDoor();
        using (var idle = new WardenWalkBench(graph.Connect(floor), true)) idle.DismissWithWater();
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

    private static void SplitBanks(INavigationService navigation)
    {
        using var empty = new WardenWalkBench(navigation, false);
        var water = WardenEquipment.Bucket;
        empty.reserver.ReserveExactStockAmount(empty.supply, water);
        Require(!empty.actor.TryLaunch(empty.station) && empty.actor.ResponseReason == WardenResponseReason.OtherWork &&
            empty.reserver.HasReservedStock, "Dispatch took over an existing reservation");
        empty.reserver.UnreserveStock();

        empty.supply.ReserveStock(water);
        Require(!empty.actor.TryLaunch(empty.station) && empty.actor.ResponseReason == WardenResponseReason.NoWater &&
            empty.supply.UnreservedAmountInStock("Water") == 0, "Dispatch took another worker's water");
        empty.supply.UnreserveStock(water);

        Require(!empty.actor.TryLaunch(empty.station) && empty.actor.ResponseReason == WardenResponseReason.UnsafeRoute &&
            empty.actor.Phase == WardenPhase.Idle && empty.walks.Count == 0 && !empty.reserver.HasReservedStock &&
            empty.supply.UnreservedAmountInStock("Water") == 1, "Failed refill kept a job or its water");

        using var loaded = new WardenWalkBench(navigation, true);
        loaded.Spray(new Vector3(6.5f, 1, 4.5f));
        Debug.Log("BENCH split banks refused the refill and spent only the carried water");
    }

    // A raised crown has exactly one throwing position six steps from
    // the station. A parallel lane starts after the station entrance.
    private static void Crossings(TerrainRoutes graph, string phase, string directory)
    {
        var floor = new List<Vector3> { Door + Vector3.back };
        for (int x = 0; x <= 6; x++) floor.Add(Door + Vector3.right * x);
        for (int x = 1; x <= 5; x++) floor.Add(Door + Vector3.right * x + Vector3.forward);
        var navigation = graph.Connect(floor);
        var stop = new Vector3(6.5f, 1, 4.5f);
        if (phase == "verify") return;
        if (phase == "load")
        {
            var save = ReadWorld(Path.Combine(directory, "lane-Approaching.json"));
            using var resumed = new WardenWalkBench(navigation, true, save, crossing: true);
            resumed.Smoke(4, 3);
            resumed.ResumeCrossing(stop);
            using var blocked = new WardenWalkBench(navigation, true, save, crossing: true);
            blocked.Smoke(4, 3);
            blocked.Smoke(5, 3);
            blocked.ReturnToStation(1);
            Debug.Log("BENCH crossing resumed, closed on load and returned one water");
            return;
        }
        ShortCrossings(graph, floor, stop);
        using (var cliff = new WardenWalkBench(navigation, false, crossing: true))
        {
            cliff.board.LightHighShelf(eastbound: true);
            Require(!cliff.actor.TryLaunch(cliff.station) && !cliff.actor.TryLaunch(cliff.station) &&
                cliff.supply.UnreservedAmountInStock("Water") == 1 && cliff.walks.Count == 0,
                "Warden left or reserved water before finding the low fire");
            Set(cliff.resources, "<FieldRevision>k__BackingField", 1L);
            cliff.Spray(Door, stop);
            Debug.Log("BENCH frontage Warden refilled once and sprayed the lower fire");
        }
        using var clear = new WardenWalkBench(navigation, true, crossing: true);
        clear.Spray(stop);
        using var closed = new WardenWalkBench(navigation, false, crossing: true);
        closed.Smoke(4, 3);
        closed.Smoke(5, 3);
        Require(!closed.actor.TryLaunch(closed.station) &&
            closed.actor.ResponseReason == WardenResponseReason.NoSafeFire &&
            !closed.reserver.HasReservedStock && closed.supply.UnreservedAmountInStock("Water") == 1 &&
            closed.walks.Count == 0, "A closed crossing must leave water available");
        Require(closed.station.Obstruction?.Inspect(closed.field) == new RouteHazardSite(3, 4, 2, RouteHazard.Smoke),
            "Missing station locator on a failed dispatch");
        closed.Smoke(5, 0);
        Require(closed.actor.TryLaunch(closed.station) && closed.station.Obstruction is null,
            "Station retained its old warning after finding a side lane");
        var entry = new Vector3(1.5f, 1, 5.5f);
        var exit = new Vector3(5.5f, 1, 5.5f);
        using var packed = new WardenWalkBench(navigation, true, crossing: true);
        packed.Smoke(4, 1, 1);
        packed.Spray(entry, exit, stop);
        using var refill = new WardenWalkBench(navigation, false, crossing: true);
        refill.Smoke(4, 3);
        Require(refill.actor.TryLaunch(refill.station), "Missing refill");
        int tick = 0;
        while (refill.walks.Count < 3 && ++tick < 24) refill.Advance();
        Require(refill.actor.Detouring && refill.walks.Last() == exit && refill.host.transform.position.z > 5,
            "Did not start crossing the side lane");
        Debug.Log($"BENCH crossing save {refill.host.transform.position} tick={tick}");
        refill.Save(directory, "lane");
        refill.Aim(new[] { Door, entry, exit, stop }, tick);
        refill.Commit();
        Debug.Log("BENCH crossing clear, blocked, loaded through side lane, refilled through side lane");
    }

    private static void ShortCrossings(TerrainRoutes graph, List<Vector3> floor, Vector3 stop)
    {
        // Truncate the approach, the departure, then both ends of the
        // parallel lane. The stop and the obstruction stay fixed.
        foreach (var (begin, end) in new[] { (2, 5), (1, 4), (2, 4) })
        {
            var lane = floor.Where(p => p.z < 5 || (int)p.x >= begin && (int)p.x <= end);
            var navigation = graph.Connect(lane);
            var entry = new Vector3(begin + .5f, 1, 5.5f);
            var exit = new Vector3(end + .5f, 1, 5.5f);
            using var loaded = new WardenWalkBench(navigation, true, crossing: true);
            loaded.Smoke(4, 3);
            loaded.Spray(entry, exit, stop);

            using var back = new WardenWalkBench(navigation, false, crossing: true);
            back.Smoke(4, 1, 1);
            Require(back.actor.TryLaunch(back.station), "Missing refill for short lane");
            back.Aim(new[] { Door, entry, exit, stop }, 0);
            back.Recall();
            Require(back.walks.Skip(4).SequenceEqual(new[] { exit, entry, Door }),
                "Unexpected return through short lane: " + string.Join(", ", back.walks));
        }

        using var gap = new WardenWalkBench(graph.Connect(floor.Where(p =>
            p.z < 5 || (int)p.x is 2 or 4)), false, crossing: true);
        gap.Smoke(4, 3);
        Require(!gap.actor.TryLaunch(gap.station) && gap.walks.Count == 0 &&
            gap.supply.UnreservedAmountInStock("Water") == 1, "Crossed a gap or held its water");
        Debug.Log("BENCH short lanes: three layouts outbound and back, closed gap");
    }

    private void ResumeCrossing(Vector3 stop)
    {
        Require(actor.Phase == WardenPhase.Approaching && tank.AmountInStock("Water") == 1,
            "Missing loaded crossing");
        int ticks = 0;
        while (actor.Phase != WardenPhase.AwaitingApplication && ++ticks < 64) Advance();
        Require(walks.Last() == stop && field.AtSafeEndpoint(host.transform.position, stop),
            "Restored Warden missed the final stop");
        Debug.Log($"BENCH crossing resume stops={string.Join(", ", walks)} ticks={ticks}");
        Commit();
    }

    private void Smoke(int y, byte density, byte pollution = 0) =>
        board.Air[ResponseBoard.Grid.ToIndex(3, y, 2)] =
            new WildfireTransportFieldState(0, density, pollution, 0, 0, false).Pack();

    private static readonly Vector3 West = new(2.5f, 1, 4.5f);

    private void RecordTrip(string directory)
    {
        Require(actor.TryLaunch(station), "Missing station trip");
        Advance();
        Require(actor.Phase == WardenPhase.Fetching && reserver.HasReservedStock, "Missing station reservation");
        Save(directory);
        int ticks = 1;
        while (actor.Phase == WardenPhase.Fetching && ++ticks < 100) Advance();
        Require(actor.Phase == WardenPhase.Approaching && !reserver.HasReservedStock, "Did not refill");
        Save(directory);
        Aim(new[] { Door, West }, ticks);
        Save(directory);
        Commit();
        Save(directory);
        InterruptAndRefill();
    }

    private void Resume(WardenPhase phase)
    {
        Require(actor.Phase == phase && actor.SprayNumber == 0, "Unexpected restored Warden phase");
        if (phase == WardenPhase.Returning) ReturnToStation(0);
        else
        {
            bool refill = phase == WardenPhase.Fetching;
            Require(reserver.HasReservedStock == refill && tank.IsEmpty == refill &&
                supply.IsEmpty != refill, "Incorrect loaded reservation or cargo");
            if (phase != WardenPhase.AwaitingApplication) Aim(refill ? new[] { Door, West } : new[] { West }, 0);
            Commit();
        }
        Debug.Log($"BENCH Warden restored {phase} sprays={actor.SprayNumber}");
    }

    // A full station can leave a loaded Warden between jobs. No executor
    // will tick when the player pauses that station after the walk ends.
    private void DismissWithWater()
    {
        var worker = actor.GetComponent<Worker>();
        Set(station.Workplace, "_assignedWorkers", new List<Worker> { worker });
        var manager = actor.GetComponent<BehaviorManager>();
        Set(manager, "_runningExecutor", null);
        Set(manager, "_rootBehaviors", BucketWalkBench.AdultRoots());
        var recovery = actor.GetComponent<BorrowedDutyBehavior>();
        recovery.Awake();
        recovery.PostInitializeEntity();
        actor.PostInitializeEntity();
        recovery.Defer(); // Observe the assignment before any district search.
        recovery.Decide(null);
        Require(worker.Employed && !recovery.ReturnAssigned, "Claimed an employed Warden's tank");
        CheckTankReturnPanel(worker, manager, recovery);
        Debug.Log("BENCH idle Warden retained water until dismissal, then showed the hold and return");
    }

    private void CheckTankReturnPanel(Worker worker, BehaviorManager manager, BorrowedDutyBehavior recovery)
    {
        var duty = actor.GetComponent<BorrowedDutyExecutor>();
        Set(duty, "_manager", manager);
        Set(duty, "_returnBehavior", recovery);
        Set(duty, "_equipment", actor.GetComponent<WardenEquipment>());
        var loc = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        loc.Initialize(new Dictionary<string, string>
        {
            ["Wildfire.Warden.TankWater"] = "One spray",
            ["Wildfire.Warden.TankHeld"] = "Held",
            ["Wildfire.Warden.TankReturn"] = "Returning"
        });
        var panel = new BrigadeDutyFragment(loc, new BrigadeMarkers(null), NativeBench.Tips(loc));
        var root = panel.InitializeFragment();
        var label = root.Q<Label>("WildfireBrigadeDuty");
        panel.ShowFragment(actor);
        Require(root.style.display == DisplayStyle.None, "Employed Warden showed a district return");
        worker.Unemploy();
        panel.UpdateFragment();
        Require(!recovery.ReturnAssigned && label.text == "Held", "Dismissal needed a tick to reveal the water");
        recovery.Decide(null);
        Require(!worker.Employed && recovery.RecoveryReady && recovery.ReturningTank &&
            tank.AmountInStock("Water") == 1, "Dismissed Warden stranded a full tank");
        panel.UpdateFragment();
        Require(!actor.WearingGear && label.text == "Held", "Dismissed Warden hid the waiting water");

        duty.RestoreDuty((int)BorrowedDutyPhase.Returning, 0, false, waterSortie: false, returnOnly: true);
        Set(manager, "_runningExecutor", duty);
        panel.UpdateFragment();
        Require(actor.WearingGear && label.text == "Returning", "District return advertised a spray");
        Set(manager, "_runningExecutor", null);
        panel.UpdateFragment();
        Require(!actor.WearingGear && label.text == "Held", "Interrupted return lost its water label");

        tank.TakeExisting(WardenEquipment.Bucket);
        recovery.Returned();
        panel.UpdateFragment();
        Require(root.style.display == DisplayStyle.None, "Stale tank label after deposit");
        panel.ClearFragment();
    }

    // Change only the employer after loading. Both posts remain open
    // at the same coordinates, so access and distance cannot cancel the job.
    private void TransferTo(WardenStation other)
    {
        var worker = actor.GetComponent<Worker>();
        Set(worker, "<Workplace>k__BackingField", other.Workplace);
        Require(worker.Employed && worker.Workplace != station.Workplace && station.Operational &&
            other.Operational, "Expected two open stations and a new assignment");
        Debug.Log($"BENCH Warden transferred during {actor.Phase}");
    }

    private void Recall()
    {
        station.DisableComponent();
        CheckRecall();
    }

    private void CheckRecall()
    {
        var phase = actor.Phase;
        Require(!actor.TryPrepareApplication(out _, out _), "Recalled Warden still prepared a spray");
        Require(actor.Tick(.01f) == ExecutorStatus.Running && actor.Phase == WardenPhase.Returning &&
            !reserver.HasReservedStock, "Did not release Warden duty");
        ReturnToStation(1);
        Debug.Log($"BENCH Warden recalled {phase} without spending water");
    }

    // The walker can stop before the executor handles arrival. A fresh
    // observation in that interval cannot rely on a remaining path check.
    private void SmokeAtDoor()
    {
        int carried = tank.AmountInStock("Water");
        var phase = carried == 0 ? WardenPhase.Fetching : WardenPhase.Returning;
        Require(actor.TryLaunch(station), "Missing station trip");
        if (phase == WardenPhase.Returning)
        {
            station.DisableComponent();
            Require(actor.Tick(.01f) == ExecutorStatus.Running, "Missing station recall");
        }

        bool blocked = false;
        for (int tick = 0; tick < 100 && actor.Phase != WardenPhase.Idle; tick++)
        {
            speed.Tick();
            rig.Walker.Tick();
            if (!blocked && rig.Walker.Stopped() && field.AtSafeEndpoint(host.transform.position, Door))
            {
                Require(actor.Phase == phase, $"Missed station arrival during {phase}");
                board.Air[ResponseBoard.Grid.ToIndex(0, 4, 2)] =
                    new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
                Set(resources, "<FieldRevision>k__BackingField", 1L);
                Require(!field.SafePosition(Door), "Smoke did not block the station");
                blocked = true;
            }
            actor.Tick(.01f);
            rig.Mover.Tick();
            if (blocked)
                Require(!reserver.HasReservedStock && supply.UnreservedAmountInStock("Water") == 1 - carried &&
                    tank.AmountInStock("Water") == carried && actor.SprayNumber == 0,
                    $"Warden exchanged water or kept a reservation at a smoke-blocked station during {phase}");
        }
        Require(blocked && actor.Phase == WardenPhase.Idle && field.SafePosition(host.transform.position),
            $"Warden failed to withdraw from smoke during {phase}");
        Debug.Log($"BENCH Warden refused smoke-blocked station during {phase}");
    }

    private void ReturnToStation(int expectedWater)
    {
        for (int ticks = 0; actor.Phase != WardenPhase.Idle && ticks < 100; ticks++)
        {
            Require(!actor.TryPrepareApplication(out _, out _) && actor.SprayNumber == 0 &&
                tank.AmountInStock("Water") + supply.AmountInStock("Water") == expectedWater, "Water changed on return");
            speed.Tick();
            rig.Walker.Tick();
            actor.Tick(.01f);
            rig.Mover.Tick();
        }
        Require(actor.Phase == WardenPhase.Idle && field.AtSafeEndpoint(host.transform.position, Door) &&
            !actor.WearingGear && tank.IsEmpty && supply.UnreservedAmountInStock("Water") == expectedWater &&
            actor.SprayNumber == 0, "Did not settle the return");
    }

    private void Advance()
    {
        Require(!actor.TryPrepareApplication(out _, out _), "Early discharge");
        speed.Tick();
        rig.Walker.Tick();
        Require(actor.Tick(.01f) == ExecutorStatus.Running, "Warden walk cancelled: " + actor.Status);
        rig.Mover.Tick();
        Require(field.SafePosition(host.transform.position) && actor.WearingGear, "Unsafe or unprotected walk");
    }

    private void Spray(params Vector3[] expected)
    {
        Require(actor.TryLaunch(station), "No Warden launch: " + actor.Status);
        Aim(expected, 0);
        Commit();
    }

    private void Aim(Vector3[] expected, int tick)
    {
        while (actor.Phase != WardenPhase.AwaitingApplication && ++tick < 200) Advance();
        Require(walks.SequenceEqual(expected) && field.AtSafeEndpoint(host.transform.position, expected.Last()),
            "Unexpected Warden route: " + string.Join(", ", walks));
        Require(!reserver.HasReservedStock && supply.IsEmpty && tank.AmountInStock("Water") == 1, "Lost water");
        Debug.Log($"BENCH Warden approach ticks={tick} stops={string.Join(", ", walks)}");
    }

    private void Commit(uint expectedSprays = 1)
    {
        Require(actor.TryPrepareApplication(out var change, out var commit) && change.CellIndex == fire &&
            change.AddWater == 3, "Missing Warden shot");
        commit();
        Require(tank.IsEmpty && actor.SprayNumber == expectedSprays && !actor.TryPrepareApplication(out _, out _), "Double spray");
    }

    public void Dispose()
    {
        actor.DeleteEntity();
        UnityEngine.Object.DestroyImmediate(host);
        UnityEngine.Object.DestroyImmediate(building);
    }
}
