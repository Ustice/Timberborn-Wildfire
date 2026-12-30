using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.Carrying;
using Timberborn.Characters;
using Timberborn.CharacterNavigation;
using Timberborn.EntitySystem;
using Timberborn.Goods;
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
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.Runtime;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed class AshWalkBench : IDisposable
{
    private readonly GameObject host = new("Gatherer");
    private readonly GameObject flag = new("Flag");
    private readonly Workplace workplace = Empty<Workplace>();
    private readonly Inventory store = Empty<Inventory>();
    private readonly Worker worker = Empty<Worker>();
    private readonly Need need = Empty<Need>();
    private readonly GoodCarrier hands = Empty<GoodCarrier>();
    private readonly GoodReserver reserver = Empty<GoodReserver>();
    private readonly ResponseBoard board = new();
    private readonly NativeResourceCoordinator resources = new();
    private readonly AshHarvestExecutor actor;
    private readonly WalkRig rig;
    private readonly WalkerSpeedManager speed;
    private readonly List<Vector3> paths = new();
    private const string Good = "ContaminatedAsh";
    private static readonly Vector3 Door = new(.5f, 1, 4.5f);
    private static readonly AshHarvestTarget Deposit = new(ResponseBoard.Grid.ToIndex(7, 4, 1), new(7.5f, 1, 4.5f), 4);

    private AshWalkBench()
    {
        var navigation = new TerrainRoutes(new(9, 9, 5)).Connect(Enumerable.Range(0, 8).Select(i => Door + i * Vector3.right));
        var registry = new EntityRegistry();
        var site = Empty<EntityComponent>();
        Set(site, "<EntityId>k__BackingField", Guid.NewGuid());
        SetState(site, "_entityState", "Initialized");
        var access = Empty<Accessible>();
        Bind(flag, site, new TemplateSpec { TemplateName = "Flag" }, workplace, store, access, new Inventories());
        Set(access, "_accesses", new List<Vector3> { Door });
        Set(access, "_accessibleValidators", new List<IAccessibleValidator>());
        access.EnableComponent();
        workplace.EnableComponent();
        ConfigureStorage(store, Goods(Good), Good, "Flag");
        registry.AddEntity(site);

        actor = new AshHarvestExecutor(board.Runtime(resources), board.Field(resources, navigation),
            resources, new ReferenceSerializer(registry), navigation, new AshHarvestRecovery(null, WalkRig.EmptyBlocks()));
        var body = Empty<Character>();
        var mortal = Empty<Mortal>();
        var manager = Empty<BehaviorManager>();
        var needs = Empty<NeedManager>();
        var list = Empty<Needs>();
        var navigator = Empty<Navigator>();
        var walk = new WalkToPositionExecutor(new PositionDestinationFactory(navigation, null));
        host.transform.position = Door;
        rig = WalkRig.Dry(host, out speed, actor, body, worker, mortal, manager, needs, navigator, walk, hands, reserver);
        Set(body, "<Alive>k__BackingField", true);
        Set(mortal, "_character", body);
        Set(worker, "<Workplace>k__BackingField", workplace);
        worker.EnableComponent();
        Set(manager, "_runningExecutor", actor);
        Set(list, "_needArray", new[] { need });
        Set(needs, "_needs", list);
        WalkRig.BindFlatTerrain(navigator);
        walk.Awake();
        actor.Awake();
        rig.Walker.StartedNewPath += (_, _) => paths.Add(rig.Walker.PathCorners.Last().Position);
    }

    internal static void Run()
    {
        using var resumed = new AshWalkBench();
        resumed.Resume();
        using var washed = new AshWalkBench();
        washed.Washout();
        using var missed = new AshWalkBench();
        missed.EmptyReceipt();
        using var interrupted = new AshWalkBench();
        interrupted.Interrupt();
        using var pickup = new AshWalkBench();
        pickup.ReplacedLoad(restoring: false);
        using var recovery = new AshWalkBench();
        recovery.ReplacedLoad(restoring: true);
        Debug.Log("BENCH ash rejected a replacement load during pickup and post-load recovery");
        Debug.Log("BENCH ash reload, washout and empty receipt each finished with one walk per leg and one deposit");
        Debug.Log("BENCH ash critical need cancelled before receipt, delivered after losing employment");
    }

    // Keep the worker, employer and reserved capacity in place. Reload only
    // the executor so the next owned tick must deal with the saved path.
    private void Reload()
    {
        var saved = new SerializedEntity(Guid.NewGuid(), "Gatherer");
        actor.Save(new EntitySaver(saved));
        actor.Load(new EntityLoader(saved));
        actor.PostInitializeEntity();
    }

    private void Launch(AshHarvestTarget target)
    {
        var ash = WildfireTransportFieldState.Empty with { Ash = 1, AshContamination = target.Contamination };
        board.Air[target.CellIndex] = ash.Pack();
        paths.Clear();
        Require(actor.TryLaunch(workplace, store, target) && reserver.HasReservedCapacity, "Missing ash reservation");
    }

    private void Resume()
    {
        Launch(Deposit);
        paths.Clear();
        Reload();
        Require(paths.Count == 0, "Moved before the first owned tick");
        ReachAsh();
        Collect(Deposit, 1);
        Reload();
        Deliver();
    }

    private void Interrupt()
    {
        Launch(Deposit);
        Reload();
        Set(need, "<IsCritical>k__BackingField", true);
        Require(actor.Tick(.01f) == ExecutorStatus.Failure && actor.Phase == AshHarvestPhase.Idle &&
            !reserver.HasReservedCapacity && !hands.IsCarrying && store.IsEmpty && store.HasUnreservedCapacity(Good),
            "Interrupted approach held the last slot or collected ash");

        Set(need, "<IsCritical>k__BackingField", false);
        Launch(Deposit);
        ReachAsh();
        Collect(Deposit, 1);
        Reload();
        Set(need, "<IsCritical>k__BackingField", true);
        Set(worker, "<Workplace>k__BackingField", null);
        Deliver();
    }

    private void Washout()
    {
        Launch(Deposit);
        Reload();
        board.Air[Deposit.CellIndex] = 0;
        Require(actor.Tick(.01f) == ExecutorStatus.Failure, "Kept washed-out ash job");
        Retry();
    }

    private void ReplacedLoad(bool restoring)
    {
        Launch(Deposit);
        ReachAsh();
        if (restoring)
        {
            Collect(Deposit, 1);
            Reload();
            reserver.UnreserveCapacity();
            hands.EmptyHands();
        }

        void Replace(object sender, CarriedGoodsChangedEventArgs change)
        {
            hands.CarriedGoodsChanged -= Replace;
            hands.EmptyHands();
            hands.PutGoodsInHands(new CarriedGood(new GoodAmount("FertileAsh", 1), CarriedGoodType.Uncountable));
        }
        hands.CarriedGoodsChanged += Replace;
        bool rejected = false;
        try
        {
            if (restoring) actor.CompleteCargoLoad();
            else Collect(Deposit, 1);
        }
        catch (InvalidOperationException) { rejected = true; }
        Require(rejected && store.IsEmpty && hands.CarriedGood.GoodAmount.GoodId == "FertileAsh",
            "Accepted contaminated ash after a listener replaced the load");
        if (!restoring)
        {
            Require(actor.Phase == AshHarvestPhase.ReadyToCollect, "Started a return with another load");
            return;
        }
        Require(resources.IsIndeterminate, "A changed recovery remained saveable");
        hands.EmptyHands();
        actor.CompleteCargoLoad();
        Require(!hands.IsCarrying, "Replayed recovery after a changed load");
    }

    private void EmptyReceipt()
    {
        var first = new AshHarvestTarget(ResponseBoard.Grid.ToIndex(2, 4, 1), new(2.5f, 1, 4.5f), 3);
        Launch(first);
        ReachAsh();
        Reload();
        // Another worker gets the last unit before our first tick on load.
        Collect(first, 0);
        Retry();
    }

    private void ReachAsh()
    {
        for (int i = 0; i < 40 && actor.Phase != AshHarvestPhase.ReadyToCollect; i++) Advance();
        Require(actor.Phase == AshHarvestPhase.ReadyToCollect, "Did not reach the ash");
    }

    private void Collect(AshHarvestTarget target, byte units)
    {
        Require(actor.TryPrepareCollection(out var input, out var commit) &&
            input == new FireSimAshCollectionInput(target.CellIndex, 1, target.Contamination), "Wrong ash pickup");
        board.Air[target.CellIndex] = 0;
        commit(new(input.CellIndex, 1, units, input.Contamination));
    }

    private void Retry()
    {
        Require(actor.Phase == AshHarvestPhase.Idle && !reserver.HasReservedCapacity &&
            !hands.IsCarrying && store.IsEmpty, "Cancelled pickup left a job, goods or reservation");

        Launch(Deposit);
        ReachAsh();
        Collect(Deposit, 1);
        Deliver();
    }

    private void Deliver()
    {
        Require(hands.IsCarrying && store.IsEmpty && reserver.HasReservedCapacity, "Missing ash in transit");
        for (int i = 0; i < 40 && actor.Phase != AshHarvestPhase.Idle; i++) Advance();
        Require(actor.Phase == AshHarvestPhase.Idle && !hands.IsCarrying &&
            !reserver.HasReservedCapacity && store.AmountInStock(Good) == 1, "Did not deliver exactly one contaminated ash");
        Require(paths.SequenceEqual(new[] { Deposit.WalkPosition, Door }),
            "Unexpected ash paths: " + string.Join(", ", paths));
    }

    private void Advance()
    {
        speed.Tick();
        rig.Walker.Tick();
        Require(actor.Tick(.01f) != ExecutorStatus.Failure, "Ash walk cancelled");
        rig.Mover.Tick();
    }

    public void Dispose()
    {
        actor.DeleteEntity();
        UnityEngine.Object.DestroyImmediate(host);
        UnityEngine.Object.DestroyImmediate(flag);
    }
}
