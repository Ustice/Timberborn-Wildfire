using System.Reflection;
using System.IO;
using Timberborn.Persistence;
using System.Runtime.Serialization;
using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.Emptying;
using Timberborn.BlockingSystem;
using Timberborn.Goods;
using Timberborn.Common;
using Timberborn.Carrying;
using Timberborn.Characters;
using Timberborn.CharacterNavigation;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.MortalSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Begin immediately after the bank credited one bucket. The navigation
// geometry is supplied. The volunteer executor, walker and bucket are real.
internal sealed partial class BucketWalkBench : IDisposable
{
    private readonly GameObject host = new("Bucket runner");
    private readonly GameObject building = new("Volunteer workplace");
    private readonly GameObject tower = new("Bell");
    private readonly GameObject keeper = new("Keeper");
    private readonly IDayNightCycle dutyClock = Clock();
    private readonly ResponseBoard board = new();
    private readonly FireSafetyField field;
    private readonly NativeResourceCoordinator resources;
    private readonly WalkRig rig;
    private readonly WalkerSpeedManager speed;
    private readonly BorrowedDutyExecutor actor;
    private readonly BorrowedDutyBehavior recovery;
    private readonly Inventory bucket = Empty<Inventory>();
    private readonly int fire = ResponseBoard.Grid.ToIndex(4, 4, 3);
    private readonly Vector3 approach = new(4.5f, 1, 6.5f);
    private readonly FireBellStation bell;
    private readonly ReferenceSerializer references;
    private int legs;
    private float uninterrupted;
    private static readonly PropertyKey<float> Arrival = new("ControlArrival");

    private static readonly ComponentKey Spot = new("Bench");
    private static readonly PropertyKey<Vector3> Position = new("Position");
    private static readonly PropertyKey<float> Hours = new("Hours");
    private readonly EntityComponent owner, site, station;

    private sealed class Lane(INavigationService navigation, int fireRow, Vector3? stop = null, bool cliff = false)
    {
        internal Lane(INavigationService navigation, Vector3 departure, Vector3Int fire) : this(navigation, fire.y)
        {
            Departure = departure;
            FireIndex = ResponseBoard.Grid.ToIndex(fire.x, fire.y, fire.z);
        }
        internal Vector3? Departure { get; }
        internal int FireIndex { get; } = ResponseBoard.Grid.ToIndex(4, fireRow, 3);
        internal INavigationService Navigation { get; } = navigation;
        internal bool Cliff { get; } = cliff;
        internal Vector3? Stop { get; } = stop;
    }

    private BucketWalkBench(SerializedWorld saved = null, Lane lane = null,
        bool backup = false, WaterBench pond = null, int competing = 0)
    {
        bool withSupply = backup || pond != null;
        if (backup && pond == null)
            pond = dryShore = new WaterBench(0, 0);
        resources = pond?.Resources ?? new NativeResourceCoordinator();
        var navigation = lane?.Navigation ?? new FlatNavigation();
        var registry = new EntityRegistry();
        references = new ReferenceSerializer(registry);
        field = board.Field(resources, navigation, pond?.World);
        var supply = pond?.Supply(registry, navigation) ?? default;
        bell = new FireBellStation(new FireBellMobilization(new FireBellRoster(), field, new WardenTargetSelector(field),
            supply.Sources, supply.Shore, resources));
        var workplace = Empty<Workplace>();
        var depot = Empty<Inventory>();
        SerializedEntity Record(string name) => saved?.Entities().Single(e => e.TemplateName == name);
        owner = Entity(Record("Bucket"));
        site = Entity(Record("Workplace"));
        station = Entity(Record("Bell"));
        var district = Empty<DistrictCenter>();
        var inventories = Empty<DistrictInventoryRegistry>();
        StaffDistrict(registry, district, workplace, depot, inventories, withSupply ? Record("Bell") : null);
        if (withSupply)
        {
            var type = typeof(Inventory).Assembly.GetType("Timberborn.InventorySystem.InventoryRegistry", true);
            Set(inventories, "_publicInventoryRegistry", Activator.CreateInstance(type, new List<string> { "Water" }.AsReadOnlyList()));
            if (backup && lane != null) tankDoor = new Vector3(2.5f, 1, 3.5f);
            if (backup) SetupTank(registry, district, inventories, Record("Tank"));
            else SetupSpareBell(registry, district, Record("Spare"));
            if (saved != null) bell.Load(new EntityLoader(Record("Bell")));
        }

        (actor, recovery, rig, speed) = StaffRunner(host, owner, bucket, workplace, navigation);
        if (lane?.Departure is { } departure)
        {
            host.transform.position = departure;
            foreach (var station in new[] { bell, spare })
                Set(station.Access, "_accesses", new List<Vector3> { new(station.Access.Accesses[0].x, departure.y, .5f) });
        }
        var manager = actor.GetComponent<BehaviorManager>();
        var worker = actor.GetComponent<Worker>();
        if (saved != null || !withSupply)
        {
            recovery.PrepareRecovery();
            Require(recovery.RecoveryPrepared, recovery.UnsupportedReason ?? "Missing recovery");
        }
        if (lane != null) fire = lane.FireIndex;
        board.Cells[fire] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        if (withSupply)
        {
            Set(workplace, "_assignedWorkers", new List<Worker> { worker });
            var aim = new WardenTargetSelector(field).FindVolunteerAim(host.transform.position,
                bell.Access.Accesses[0], FireBellStation.ResponseRange);
            Require(aim.HasValue, "No throwing position for the volunteer");
            approach = aim.Value.Approach;
        }
        else if (lane == null) Cover(2);
        else if (lane.Stop is { } stop) approach = stop;
        else
        {
            var selector = new WardenTargetSelector(field);
            var origin = new Vector3(4.5f, 1, .5f);
            var target = selector.FindVolunteerAim(origin, bell.Access.Accesses[0], FireBellStation.ResponseRange);
            Require(target is { Obstruction: null } && target.Value.CellIndex == fire && target.Value.Approach == new Vector3(3.5f, 1, 3.5f),
                "Did not choose the connected corner");
            approach = target.Value.Approach;
            Require(selector.TryFindTarget(origin, bell.Access.Accesses[0], out var warden) && warden == new WardenTarget(fire, approach),
                "Warden could not use the corner");
        }
        if (backup && lane != null) DispatchBeyondSmoke(workplace, district, inventories, lane.Cliff);
        else if (competing > 0) DispatchPastBusyShops(workplace, navigation, competing);
        else if (saved == null && (spare != null || dryShore != null)) DispatchWhileBusy(workplace, navigation);
        else if (saved == null && backup) DispatchTank(workplace, true);
        else if (saved == null)
        {
            recovery.BindReturn(depot);
            Set(actor, "_donor", workplace);
            actor.RestoreDuty((int)BorrowedDutyPhase.ApproachingFire, .25f, false, waterSortie: true, returnOnly: false);
            Set(actor, "_waterRoutePending", true);
            Set(actor, "_origin", host.transform.position);
            Set(actor, "_waterTrip", new BorrowedWaterTrip(null, null, fire, approach, depot, () => true) { Bell = bell });
            bucket.GiveProduced(WardenEquipment.Bucket);
        }
        else
        {
            var loader = new EntityLoader(Record("Bucket"));
            var spot = loader.GetComponent(Spot);
            host.transform.position = spot.Get(Position);
            uninterrupted = spot.Get(Arrival);
            bucket.Load(loader);
            recovery.Load(loader);
            actor.Load(loader);
            Require(actor.ElapsedHours == spot.Get(Hours) && (actor.Rejoining || actor.Phase == BorrowedDutyPhase.Returning) &&
                recovery.ReturnDestination == (spare?.Returns ?? tank ?? depot) &&
                bucket.AmountInStock("Water") == (actor.Phase == BorrowedDutyPhase.FetchingWater ? 0 : 1), "Lost time, trip, return depot or cargo");
            actor.PostInitializeEntity();
        }
        Set(manager, "_runningExecutor", actor);
        if (lane?.Stop != null) return;
        rig.Walker.StartedNewPath += (_, _) =>
        {
            legs++;
            Debug.Log($"BENCH bypass {legs} heading to {rig.Walker.PathCorners[rig.Walker.PathCorners.Count - 1].Position} hours={actor.ElapsedHours:F2}");
        };
    }

    private (BorrowedDutyExecutor, BorrowedDutyBehavior, WalkRig, WalkerSpeedManager) StaffRunner(
        GameObject host, EntityComponent owner, Inventory bucket, Workplace workplace, INavigationService navigation)
    {
        var district = workplace.GetComponent<DistrictBuilding>().District;
        var manager = Empty<BehaviorManager>();
        var equipment = new WardenEquipment(resources);
        var worker = Empty<Worker>();
        var hours = Empty<WorkerWorkingHours>();
        var character = Empty<Character>();
        var mortal = Empty<Mortal>();
        var needs = Empty<NeedManager>();
        var list = Empty<Needs>();
        var navigator = Empty<Navigator>();
        var walk = new WalkToPositionExecutor(new PositionDestinationFactory(navigation, null));
        var actor = new BorrowedDutyExecutor(field, resources, references, navigation, bell.Mobilization.Roster);
        var recovery = new BorrowedDutyBehavior(resources, references, dutyClock);
        host.transform.position = new Vector3(4.5f, 1, .5f);
        var rig = WalkRig.Dry(host, out var speed, owner, actor, recovery, manager, bucket, equipment, new Inventories(),
            worker, character, mortal, needs, hours, navigator, walk, Empty<GoodCarrier>(), Empty<GoodReserver>(),
            Empty<WorkRefuser>());
        Set(actor.GetComponent<Citizen>(), "<AssignedDistrict>k__BackingField", district);
        Set(worker, "<Workplace>k__BackingField", workplace);
        Set(hours, "_ignoreWorkingHours", true);
        Set(character, "<Alive>k__BackingField", true);
        Set(mortal, "_character", character);
        Set(list, "_needArray", Array.Empty<Need>());
        Set(needs, "_needs", list);
        worker.EnableComponent();
        ConfigureStorage(bucket, Goods("Water"), "Water", "Wildfire.WardenEquipment");
        equipment.InitializeInventory(bucket);
        equipment.Awake();
        WalkRig.BindFlatTerrain(navigator);
        walk.Awake();
        actor.Awake();
        recovery.Awake();
        Set(manager, "_rootBehaviors", AdultRoots());
        recovery.PostInitializeEntity();
        return (actor, recovery, rig, speed);
    }

    private void DispatchWhileBusy(Workplace workplace, INavigationService navigation)
    {
        var other = new GameObject("Colleague at work");
        var cargo = Empty<Inventory>();
        var (busy, binding, _, _) = StaffRunner(other, Entity(null), cargo, workplace, navigation);
        var manager = busy.GetComponent<BehaviorManager>();
        var job = busy.GetComponent<WalkToPositionExecutor>();
        var colleague = busy.GetComponent<Worker>();
        var ready = actor.GetComponent<Worker>();
        Set(manager, "_runningExecutor", job);
        try
        {
            var crews = bell.Mobilization;
            var near = host.transform.position;
            var far = bell.Access.Accesses[0] + Vector3.right * (FireBellStation.ResponseRange + .25f);
            Set(workplace, "_assignedWorkers", new List<Worker> { colleague });
            other.transform.position = far;
            crews.UpdateSingleton();
            var status = crews.Observe(bell);
            Debug.Log($"BENCH range standby={status.Standby} pending={status.Pending} staffed={bell.Staffing.Staffed}");
            Require(status.Standby == BellStandby.OutOfRange && status.Pending == 0 && bell.Staffing.Staffed == 1,
                "A staffed but distant crew got no range guidance");
            Require(!binding.RecoveryPrepared && !recovery.RecoveryPrepared, "Distant workplace armed without an offer");
            Set(crews, "_nextRefresh", 0f);
            // Test a colleague one tile away on a shore trip. A dry-bank
            // backup trip can be shared at the same surveyed departure.
            other.transform.position = spare != null ? near + Vector3.right : near;
            if (spare != null) DispatchSpare(workplace);
            else
            {
                Set(workplace, "_assignedWorkers", new List<Worker> { colleague, ready });
                DispatchTank(workplace, false);
            }
            Require(!crews.IsArmedAt(workplace) && !crews.TryOffer(workplace, busy) &&
                busy.Phase == BorrowedDutyPhase.Idle && !binding.ReturnAssigned && cargo.IsEmpty &&
                !string.IsNullOrEmpty(manager.RunningExecutor.Name), "Stole a busy worker or duplicated a trip");
            Debug.Log($"BENCH coworker took the bucket, tank={actor.PendingTank != null}, first worker still on the job");
        }
        finally
        {
            Set(workplace, "_assignedWorkers", new List<Worker> { ready });
            busy.DeleteEntity();
            UnityEngine.Object.DestroyImmediate(other);
        }
    }

    private void StaffDistrict(EntityRegistry registry, DistrictCenter district, Workplace workplace, Inventory depot,
        DistrictInventoryRegistry inventories, SerializedEntity saved)
    {
        var service = Empty<DistrictBuilding>();
        var donor = new FireBrigadeWorkplace(bell.Mobilization.Roster);
        BindWithLookups(building, new[] { typeof(WardenStation) }, site, new TemplateSpec { TemplateName = "Workshop.Folktails" }, workplace, Empty<PausableBuilding>(),
            service, district, depot, donor, inventories, new Inventories());
        donor.Awake();
        donor.SetVolunteers(true);
        donor.OnEnterFinishedState();
        var access = Empty<Accessible>();
        Set(access, "_accesses", new List<Vector3> { new(1.5f, 1, .5f) });
        Set(bell, "<Access>k__BackingField", access);
        var post = Empty<Workplace>();
        var gate = Empty<Enterable>();
        var coverage = Empty<DistrictBuilding>();
        var validator = Empty<Emptiable>();
        bell.Returns = Empty<Inventory>();
        BindWithLookups(tower, new[] { typeof(IInventoryValidator) }, station, new TemplateSpec { TemplateName = "Bell" },
            post, Empty<PausableBuilding>(), coverage, gate, bell, access, validator,
            new BlockableObject(), bell.Returns, new Inventories());
        Set(access, "_accessibleValidators", new List<IAccessibleValidator>());
        access.EnableComponent();
        validator.EnableComponent();
        ConfigureStorage(bell.Returns, Goods("Water"), StorableGood.CreateGiveableAndTakeable("Water"),
            "Wildfire.BucketReturns", FireBellStation.BrigadeLimit);
        Set(bell.Returns, "<PublicOutput>k__BackingField", true);
        // Keep the tank-specific fixtures dependent on tank availability.
        if (saved != null) bell.Returns.Load(new EntityLoader(saved));
        else bell.Returns.GiveExisting(new GoodAmount("Water", FireBellStation.BrigadeLimit));
        bell.Returns.Disable();
        Set(coverage, "<District>k__BackingField", district);
        var attendant = Empty<Worker>();
        var entry = Empty<Enterer>();
        var shift = Empty<WorkerWorkingHours>();
        Bind(keeper, attendant, entry, shift);
        Set(shift, "_ignoreWorkingHours", true);
        Set(entry, "<CurrentBuilding>k__BackingField", gate);
        Set(attendant, "<Workplace>k__BackingField", post);
        Set(post, "_assignedWorkers", new List<Worker> { attendant });
        Set(bell, "<Workplace>k__BackingField", post);
        Set(bell, "<Finished>k__BackingField", true);
        bell.OnEnterFinishedState();
        post.EnableComponent();
        attendant.EnableComponent();
        registry.AddEntity(station);
        Require(donor.Volunteers && bell.HasKeeper, "Bell unavailable");
        Set(service, "<District>k__BackingField", district);
        registry.AddEntity(site);
        ConfigureStorage(depot, Goods("Water"), "Water", "Depot");
        workplace.EnableComponent();
    }

    internal static IDayNightCycle Clock()
    {
        var time = typeof(IDayNightCycle).Assembly;
        var clock = FormatterServices.GetUninitializedObject(time.GetType("Timberborn.TimeSystem.DayNightCycle", true));
        var spec = FormatterServices.GetUninitializedObject(time.GetType("Timberborn.TimeSystem.DayNightCycleSpec", true));
        Set(spec, "<ConfiguredDayLengthInTicks>k__BackingField", 768);
        Set(clock, "_dayNightCycleSpec", spec);
        return (IDayNightCycle)clock;
    }

    internal static object EndKeeperShift(WorkerWorkingHours shift)
    {
        var clock = Clock();
        var hours = new WorkingHoursManager(null, clock, null);
        Set(hours, "_workedPartOfDay", 16f / 24);
        Set(hours, "<EndHours>k__BackingField", 16f);
        Set(shift, "_workingHoursManager", hours);
        Set(shift, "_ignoreWorkingHours", false);
        Set(clock, "_ticksPassedToday", 512);
        return clock;
    }

    private void CheckKeeperShift()
    {
        var worker = bell.Workplace.AssignedWorkers.Single();
        var shift = worker.GetComponent<WorkerWorkingHours>();
        var entry = worker.GetComponent<Enterer>();
        var gate = entry.CurrentBuilding;
        var clock = EndKeeperShift(shift);
        var coverage = new FireResponseCoverage();
        coverage.Bells.Add(bell);
        Require(!bell.HasKeeper && bell.KeeperIssue == BellStandby.OffDuty &&
            coverage.AlertKey(ResponseBoard.Grid, fire) == "Wildfire.FireAlert.KeeperOffDuty" &&
            coverage.AlertKey(ResponseBoard.Grid, fire, true) == "Wildfire.BuildingFire.KeeperOffDuty",
            "Shift ended inside the bell");
        Set(entry, "<CurrentBuilding>k__BackingField", null);
        Set(clock, "_ticksPassedToday", 511);
        Require(bell.KeeperIssue == BellStandby.AwaitingKeeper, "On shift away from the bell");
        Set(entry, "<CurrentBuilding>k__BackingField", gate);
        Require(bell.HasKeeper, "On shift at the bell");
        Set(clock, "_ticksPassedToday", 512);
        Set(shift, "_ignoreWorkingHours", true);
        Require(bell.HasKeeper, "Keeper who ignores working hours");
        Set(bell.Workplace, "_assignedWorkers", new List<Worker>());
        Require(bell.KeeperIssue == BellStandby.NoKeeper, "Unstaffed bell");
    }

    private static EntityComponent Entity(SerializedEntity saved)
    {
        var entity = Empty<EntityComponent>();
        Set(entity, "<EntityId>k__BackingField", saved?.Id ?? Guid.NewGuid());
        SetState(entity, "_entityState", "Initialized");
        return entity;
    }

    internal static List<RootBehavior> AdultRoots()
    {
        var anchors = (string[])typeof(global::Wildfire.Timberborn.Compatibility.TimberbornAdultRecoveryRoots)
            .GetField("Anchors", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        return anchors.Select(name => (RootBehavior)FormatterServices.GetUninitializedObject(
            Assembly.Load(name.Substring(0, name.LastIndexOf('.'))).GetType(name, true))).ToList();
    }

    private void Cover(int radius)
    {
        for (int x = 4 - radius; x <= 4 + radius; x++)
            board.Air[ResponseBoard.Grid.ToIndex(x, 2, 2)] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
    }

    private void CheckPanel()
    {
        var loc = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        loc.Initialize(new Dictionary<string, string>
        {
            ["Wildfire.FireBell.Detour"] = "Bypassing",
            ["Wildfire.FireBell.Crew"] = "{0} / {1}",
            ["Wildfire.FireBell.CrewFetching"] = "Fetch {0}",
            ["Wildfire.FireBell.CrewFetchingTank"] = "Tank {0}",
            ["Wildfire.FireBell.CrewFetchingShore"] = "Shore {0}",
            ["Wildfire.FireBell.CrewDelivering"] = "Deliver {0}",
            ["Wildfire.FireBell.CrewReturning"] = "Return {0}",
            ["Wildfire.FireBell.CrewCarrying"] = "Full {0}",
            ["Wildfire.FireBell.AllCarrying"] = "All {0} full",
            ["Wildfire.FireBell.CrewDetour"] = "Deliver {0} ({1} bypass)",
            ["Wildfire.FireBell.CrewWithWater"] = "Return {0} ({1} full)"
        });
        var report = bell.Mobilization.Observe(bell);
        Require(BrigadePanel.Describe(report, loc) == "Bypassing", "Saved detour missing from panel");
        var mixed = report.Crew.Include(BorrowedDutyPhase.AwaitingApplication)
            .Include(BorrowedDutyPhase.Returning, hasWater: true);
        Require(BrigadePanel.Describe(report with { Crew = mixed }, loc) == "Deliver 2 (1 bypass) / Full 1",
            "Bell double-counted a detour or lost the full bucket on its way home");
        string Panel(BrigadeActivity crew) => BrigadePanel.Describe(
            new BrigadeReport(crew, BellStandby.NoVolunteer, 0, true), loc);
        Require(Panel(new(3, 0, 0)) == "Fetch 3", "Empty phases should stay hidden");
        Require(Panel(new(1, 1, 1)) == "Fetch 1 / Deliver 1 / Return 1", "Missing active phase");
        Require(Panel(new(0, 1, 2, 1)) == "Deliver 1 / Return 2 (1 full)", "Lost a partial water count");
        Require(Panel(new(0, 0, 3, 3)) == "All 3 full", "Repeated the full crew count");
        var backup = new BrigadeActivity().Include(BorrowedDutyPhase.FetchingWater, fromTank: true)
            .Include(BorrowedDutyPhase.Returning, hasWater: true);
        Require(Panel(backup) == "Tank 1 / Full 1", "Tank pickup hidden during a deposit");
        Require(Panel(backup.Include(BorrowedDutyPhase.FetchingWater)) == "Tank 1 / Shore 1 / Full 1",
            "Shore pickup hidden or tank runner counted twice");
    }

    private void Save(string path)
    {
        var worker = new SerializedEntity(owner.EntityId, "Bucket");
        var saver = new EntitySaver(worker);
        var spot = saver.GetComponent(Spot);
        spot.Set(Position, host.transform.position);
        spot.Set(Hours, actor.ElapsedHours);
        spot.Set(Arrival, uninterrupted);
        bucket.Save(saver);
        recovery.Save(saver);
        actor.Save(saver);
        var post = new SerializedEntity(station.EntityId, "Bell");
        var work = new SerializedEntity(site.EntityId, "Workplace");
        var store = spare?.Returns ?? tank;
        if (store == null)
        {
            WriteWorld(path, worker, work, post);
            return;
        }
        var stock = new SerializedEntity(store.GetComponent<EntityComponent>().EntityId, spare != null ? "Spare" : "Tank");
        var bellSaver = new EntitySaver(post);
        bell.Save(bellSaver);
        bell.Returns.Save(bellSaver);
        store.Save(new EntitySaver(stock));
        WriteWorld(path, worker, work, post, stock);
    }

    // An isolated ledge has an outer stop. The only connected position
    // is diagonal to the burning crown, two levels below it.
    private static void NarrowPath(string phase, string file)
    {
        var corridor = new TerrainRoutes(new(9, 9, 5)).Connect(new Vector3[]
        {
            new(4.5f, 1, .5f), new(3.5f, 1, .5f), new(3.5f, 1, 1.5f), new(3.5f, 1, 2.5f),
            new(3.5f, 1, 3.5f), new(6.5f, 1, 4.5f), new(6.5f, 1, 5.5f)
        });
        using var worker = new BucketWalkBench(phase == "save" ? null : ReadWorld(file), new Lane(corridor, 4));
        if (phase == "save")
        {
            worker.Step();
            Require(worker.legs == 1 && !worker.rig.Walker.Stopped(), "Expected movement toward corner");
            worker.Save(file);
        }
        worker.Walk(1);
        Debug.Log($"BENCH corner arrival={worker.actor.ElapsedHours:F2} position={worker.host.transform.position}");
    }

    internal static void Run(string phase, string directory)
    {
        if (phase == "save")
        {
            Recruitment();
            InterruptedThrows();
            CheckPointTrial();
            Catwalk(phase, directory, coverFire: true);
            BlockedDelivery(stillBurning: false);
            BlockedDelivery(stillBurning: true);
        }
        if (phase != "verify") Catwalk(phase, directory, coverFire: false);
        TankTrip(phase, directory);
        OverflowTrip(phase, directory);
        string moving = Path.Combine(directory, "bucket-moving.json");
        string first = Path.Combine(directory, "bucket-bend.json");
        string again = Path.Combine(directory, "bucket-again.json");
        if (phase != "verify") NarrowPath(phase, Path.Combine(directory, "bucket-corner.json"));
        if (phase == "save")
        {
            using var control = new BucketWalkBench();
            control.Walk(3);
            control.CheckKeeperShift();
            using var runner = new BucketWalkBench { uninterrupted = control.actor.ElapsedHours };
            runner.Step();
            Require(runner.actor.TakingBypass && !runner.rig.Walker.Stopped() && runner.host.transform.position.x is > 4.5f and < 7.4f,
                "Expected a moving carrier with both turns still ahead");
            runner.Save(moving);
            while (!runner.rig.Walker.Stopped() && runner.actor.ElapsedHours < 1) runner.Step();
            Require(runner.legs == 1 && runner.actor.Phase == BorrowedDutyPhase.ApproachingFire,
                "Missing first bend");
            runner.Save(first);
            Debug.Log("BENCH bucket saved at first bend");
            return;
        }
        if (phase == "load")
        {
            using var midway = new BucketWalkBench(ReadWorld(moving));
            midway.CheckPanel();
            midway.Walk(3);
            using var resumed = new BucketWalkBench(ReadWorld(first));
            resumed.CheckPanel();
            resumed.Save(again);
            resumed.Walk(2);
            return;
        }
        using var repeated = new BucketWalkBench(ReadWorld(again));
        repeated.Walk(2);
        using var clear = new BucketWalkBench(ReadWorld(again));
        Array.Clear(clear.board.Air, 0, clear.board.Air.Length);
        clear.Walk(1);
        using var blocked = new BucketWalkBench(ReadWorld(again));
        blocked.Cover(4);
        blocked.ExpectReturn("bypass_closed");
        using var recalled = new BucketWalkBench(ReadWorld(again));
        recalled.actor.RequestCancel();
        recalled.ExpectReturn(null); // Revocation prevents rejoining the bell.
        Debug.Log("BENCH bucket retained its water and return assignment after blockage or recall");
    }

    private void ExpectReturn(string reason)
    {
        var start = host.transform.position;
        Require(actor.Tick(.01f) == ExecutorStatus.Success && actor.Phase == BorrowedDutyPhase.Idle &&
            actor.WaterAbortReason == reason && legs == 0 && start == host.transform.position &&
            actor.RetainedWater && recovery.RecoveryReady && bucket.AmountInStock("Water") == 1 &&
            !actor.TryPrepareWaterApplication(out _, out _), $"Lost return after {reason}, got {actor.WaterAbortReason}");
    }

    private void Step()
    {
        Require(bucket.AmountInStock("Water") == 1 && !actor.TryPrepareWaterApplication(out _, out _), "Early throw");
        speed.Tick();
        rig.Walker.Tick();
        Require(actor.Tick(.01f) == ExecutorStatus.Running, "Walk cancelled: " + actor.WaterAbortReason);
        rig.Mover.Tick();
        Require(field.SafePosition(host.transform.position), "Worker crossed smoke");
    }

    private void ReachFire(int expected)
    {
        for (int i = 0; i < 120 && actor.Phase == BorrowedDutyPhase.ApproachingFire; i++) Step();
        Require(legs == expected && actor.Phase == BorrowedDutyPhase.AwaitingApplication &&
            field.AtSafeEndpoint(host.transform.position, approach), $"Expected final stop. Legs={legs} position={host.transform.position}");
        Require(!actor.TakingBypass, "Stale bypass at the fire");
        if (uninterrupted > 0)
            Require(expected == 1 ? actor.ElapsedHours < uninterrupted : Mathf.Approximately(actor.ElapsedHours, uninterrupted),
                $"Wrong arrival time after reload: {actor.ElapsedHours:R}, control {uninterrupted:R}");
    }

    private void Walk(int expected)
    {
        ReachFire(expected);
        Require(actor.TryPrepareWaterApplication(out var application, out var commit) &&
            application.CellIndex == fire && application.AddWater == 3, "No final bucket");
        commit();
        Require(bucket.IsEmpty && !recovery.ReturnAssigned && !actor.TryPrepareWaterApplication(out _, out _), "Double throw");
        Debug.Log($"BENCH bucket spent one water at the final stop after {legs} legs");
    }

    public void Dispose()
    {
        actor.DeleteEntity();
        dryShore?.Dispose();
        if (spare is { Finished: true }) spare.OnExitFinishedState();
        if (spareHost) UnityEngine.Object.DestroyImmediate(spareHost);
        if (tankHost) UnityEngine.Object.DestroyImmediate(tankHost);
        UnityEngine.Object.DestroyImmediate(host);
        UnityEngine.Object.DestroyImmediate(building);
        UnityEngine.Object.DestroyImmediate(tower);
        UnityEngine.Object.DestroyImmediate(keeper);
    }
}
