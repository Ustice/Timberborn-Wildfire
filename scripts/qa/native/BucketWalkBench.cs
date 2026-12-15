using System.Reflection;
using System.Runtime.Serialization;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.Carrying;
using Timberborn.Characters;
using Timberborn.CharacterNavigation;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.TemplateSystem;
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
internal sealed class BucketWalkBench : IDisposable
{
    private readonly GameObject host = new("Bucket runner");
    private readonly GameObject building = new("Volunteer workplace");
    private readonly ResponseBoard board = new();
    private readonly FireSafetyField field;
    private readonly WalkRig rig;
    private readonly WalkerSpeedManager speed;
    private readonly BorrowedDutyExecutor actor;
    private readonly BorrowedDutyBehavior recovery;
    private readonly Inventory bucket = Empty<Inventory>();
    private readonly int fire = ResponseBoard.Grid.ToIndex(4, 4, 3);
    private readonly Vector3 approach = new(4.5f, 1, 6.5f);
    private readonly FireBellStation bell;
    private readonly ReferenceSerializer references;
    private readonly NativeResourceCoordinator resources = new();
    private int legs;

    private BucketWalkBench()
    {
        var navigation = new FlatNavigation();
        var registry = new EntityRegistry();
        references = new ReferenceSerializer(registry);
        field = board.Field(resources, navigation);
        bell = new FireBellStation(new FireBellMobilization(null, field, new WardenTargetSelector(field), null, null, resources));
        var workplace = Empty<Workplace>();
        var depot = Empty<Inventory>();
        var site = Entity();
        var district = Empty<DistrictCenter>();
        var service = Empty<DistrictBuilding>();
        var access = Empty<Accessible>();
        Set(access, "_accesses", new List<Vector3> { new(1.5f, 1, .5f) });
        Set(bell, "<Access>k__BackingField", access);
        Bind(building, site, new TemplateSpec { TemplateName = "Bell" }, workplace, Empty<PausableBuilding>(),
            service, district, depot, bell, access, new Inventories());
        Set(service, "<District>k__BackingField", district);
        registry.AddEntity(site);
        ConfigureStorage(depot, Goods("Water"), "Water", "Depot");
        workplace.EnableComponent();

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
        actor = new BorrowedDutyExecutor(new BorrowedDutyFixture(), field, resources, references, navigation);
        recovery = new BorrowedDutyBehavior(resources, references, null);
        host.transform.position = new Vector3(4.5f, 1, .5f);
        rig = WalkRig.Dry(host, out speed, Entity(), actor, recovery, manager, bucket, equipment, new Inventories(),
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
        var blocks = FormatterServices.GetUninitializedObject(typeof(IBlockService).Assembly.GetType("Timberborn.BlockSystem.BlockService", true));
        var array = blocks.GetType().GetField("_blocks", BindingFlags.NonPublic | BindingFlags.Instance).FieldType;
        var provider = typeof(BucketWalkBench).GetMethod(nameof(Defaults), BindingFlags.Static | BindingFlags.NonPublic)
            .MakeGenericMethod(array.GenericTypeArguments[0]).Invoke(null, null);
        Set(blocks, "_blocks", Activator.CreateInstance(array, new Vector3Int(9, 9, 5), provider));
        Set(navigator, "_blockService", blocks);
        walk.Awake();
        actor.Awake();
        recovery.Awake();
        Set(manager, "_rootBehaviors", AdultRoots());
        recovery.PostInitializeEntity();
        recovery.PrepareRecovery();
        Require(recovery.RecoveryPrepared, recovery.UnsupportedReason ?? "Missing recovery");
        recovery.BindReturn(depot);
        Set(manager, "_runningExecutor", actor);
        Set(actor, "_donor", workplace);
        var progress = new BorrowedDutyProgress();
        progress.Restore((int)BorrowedDutyPhase.ApproachingFire, .25f, false);
        Set(actor, "_progress", progress);
        Set(actor, "_waterIntent", true);
        Set(actor, "_waterRoutePending", true);
        Set(actor, "_origin", host.transform.position);
        Set(actor, "_waterTrip", new BorrowedWaterTrip(null, null, default, fire, approach, depot, () => true) { Bell = bell });
        bucket.GiveProduced(WardenEquipment.Bucket);
        board.Cells[fire] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        Cover(2);
        rig.Walker.StartedNewPath += (_, _) => legs++;
    }

    private static Func<T> Defaults<T>() => () => default;

    private static EntityComponent Entity()
    {
        var entity = Empty<EntityComponent>();
        Set(entity, "<EntityId>k__BackingField", Guid.NewGuid());
        SetState(entity, "_entityState", "Initialized");
        return entity;
    }

    private static List<RootBehavior> AdultRoots()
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

    internal static void Run()
    {
        using var runner = new BucketWalkBench();
        runner.Walk();
    }

    private void Walk()
    {
        for (int i = 0; i < 120 && actor.Phase == BorrowedDutyPhase.ApproachingFire; i++)
        {
            Require(bucket.AmountInStock("Water") == 1 && !actor.TryPrepareWaterApplication(out _, out _), "Early throw");
            speed.Tick();
            rig.Walker.Tick();
            Require(actor.Tick(.01f) == ExecutorStatus.Running, "Walk cancelled: " + actor.WaterAbortReason);
            rig.Mover.Tick();
            Require(field.SafePosition(host.transform.position), "Worker crossed smoke");
        }
        Require(legs == 3 && actor.Phase == BorrowedDutyPhase.AwaitingApplication &&
            field.AtSafeEndpoint(host.transform.position, approach), $"Expected both bends and final stop. Legs={legs} position={host.transform.position}");
        Require(actor.TryPrepareWaterApplication(out var application, out var commit) &&
            application.CellIndex == fire && application.AddWater == 3, "No final bucket");
        commit();
        Require(bucket.IsEmpty && !recovery.ReturnAssigned && !actor.TryPrepareWaterApplication(out _, out _), "Double throw");
        Debug.Log("BENCH bucket followed both bends and spent one water at the final stop");
    }

    public void Dispose()
    {
        actor.DeleteEntity();
        UnityEngine.Object.DestroyImmediate(host);
        UnityEngine.Object.DestroyImmediate(building);
    }
}
