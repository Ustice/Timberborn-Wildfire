using System.Runtime.Serialization;
using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.Characters;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.WorkSystem;
using Timberborn.WalkingSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Settings;
using Wildfire.Timberborn.Simulation;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// A loaded worker stopped at a safe approach. The field is supplied, but the
// behavior manager, employment, inventories and Warden executor are real.
internal sealed class SprayBench : IDisposable
{
    private readonly GameObject host = new("Spray worker");
    private readonly GameObject building = new("Spray station");
    private readonly TimberbornFireWalk movement;
    private readonly WardenSortie trip = new();
    private readonly BehaviorManager manager = Empty<BehaviorManager>();
    private readonly WardenExecutor actor;
    private readonly Inventory tank = Empty<Inventory>();
    private readonly WardenEquipment gear;
    private readonly Board board = new();
    private readonly Vector3 approach = new(2.5f, 1, 4.5f);
    private readonly int original = Board.Grid.ToIndex(4, 4, 1);
    private readonly int neighbor = Board.Grid.ToIndex(3, 3, 1);

    private SprayBench()
    {
        var resources = new NativeResourceCoordinator();
        var field = board.Field(resources);
        actor = new WardenExecutor(field, new WardenTargetSelector(field), resources, null, null);
        var workplace = Empty<Workplace>();
        var access = Empty<Accessible>();
        var supply = Empty<Inventory>();
        var station = new WardenStation();
        Bind(building, workplace, Empty<PausableBuilding>(), station, access, supply, new Inventories());
        Set(access, "_accesses", new List<Vector3> { new(1.5f, 1, 1.5f) });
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
        gear = new WardenEquipment(resources);
        var rig = new WalkRig(host, actor, worker, body, mortal, manager, tank, gear, new Inventories(), needs,
            Empty<WalkToPositionExecutor>());
        rig.Walker.StartedNewPath += (_, _) => throw new InvalidOperationException("Stationary spray started a walk");
        movement = TimberbornFireWalk.Create(actor, field, () => FireWalkMode.Ignore);
        Set(actor, "_movement", movement);
        Set(worker, "<Workplace>k__BackingField", workplace);
        worker.EnableComponent();
        Set(body, "<Alive>k__BackingField", true);
        Set(mortal, "_character", body);
        Set(list, "_needArray", Array.Empty<Need>());
        Set(needs, "_needs", list);
        ConfigureStorage(tank, Goods("Water"), "Water", "Wildfire.WardenEquipment");
        gear.InitializeInventory(tank);
        tank.GiveProduced(WardenEquipment.Bucket);
        Set(actor, "_behaviorManager", manager);
        Set(actor, "_sortie", trip);
        Set(actor, "_station", station);
        Set(actor, "_worker", worker);
        Set(actor, "_equipment", gear);
        Set(actor, "_mortal", mortal);
        Set(actor, "_needs", needs);
        Set(actor, "_target", new WardenTarget(original, approach));
        host.transform.position = approach;
        Set(manager, "_runningExecutor", actor);
        board.Cells[original] = board.Cells[neighbor] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        trip.Restore((int)WardenPhase.AwaitingApplication, .01f);
    }

    internal static void Run()
    {
        using var test = new SprayBench();
        test.Check();
        using var primed = new SprayBench();
        primed.CheckFollowUp();
    }

    private void Check()
    {
        Require(actor.TryPrepareApplication(out var first, out _) && first.CellIndex == original,
            "Loaded Warden could not aim at a valid target");
        Set(manager, "_runningExecutor", null);
        Require(!actor.TryPrepareApplication(out _, out _) && gear.Loaded,
            "Interrupted Warden could still prepare a spray");
        Set(manager, "_runningExecutor", actor);
        Require(actor.TryPrepareApplication(out _, out var cancel), "Warden could not resume");
        Set(manager, "_runningExecutor", null);
        bool rejected = false;
        try { cancel(); }
        catch (InvalidOperationException) { rejected = true; }
        Require(rejected && gear.Loaded && trip.AwaitingApplication && actor.SprayNumber == 0,
            "Interrupted Warden committed a prepared spray");
        Set(manager, "_runningExecutor", actor);
        board.Cells[original] = PackedCell.Pack(0, 10, 3, 0, 1, 4);
        Require(!actor.TryPrepareApplication(out _, out _), "Spent flame accepted water");
        Require(actor.Tick(.01f) == ExecutorStatus.Running && trip.AwaitingApplication && trip.HoursInPhase > .01f,
            "Stationary retarget changed phase or reset deadline");
        Require(actor.TryPrepareApplication(out var next, out var commit) && next.CellIndex == neighbor &&
            next.AddWater == 3 && gear.Loaded, "Warden could not redirect to the nearby flame");
        commit();
        Require(!gear.Loaded && actor.SprayNumber == 1 && actor.Phase == WardenPhase.Returning &&
            !actor.TryPrepareApplication(out _, out _), "Warden did not spend one unit exactly once");
        Debug.Log("BENCH Warden ownership, in-place retarget and single discharge");
    }

    private void CheckFollowUp()
    {
        Set(gear, "<Primed>k__BackingField", true);
        Require(actor.TryPrepareApplication(out var foam, out var first) && foam.CellIndex == original,
            "Warden changed aim before spraying foam");
        board.Cells[original] = 0;
        first();
        Require(gear.Loaded && !gear.Primed && actor.AppliedFoam && actor.SprayNumber == 1 &&
            trip.Phase == WardenPhase.Retargeting, "Foam spent the water or failed to consume the cartridge");
        Require(actor.Tick(.01f) == ExecutorStatus.Running && trip.Phase == WardenPhase.Applying &&
            !actor.TryPrepareApplication(out _, out _), "Second spray skipped aim or started a new walk");
        actor.Tick(.04f);
        Require(!actor.TryPrepareApplication(out _, out _), "Second spray skipped the normal preparation time");
        actor.Tick(.02f);
        Require(actor.TryPrepareApplication(out var water, out var second) && water.CellIndex == neighbor &&
            water.AddWater == 3, "Warden could not reach the next oak from the first stop");
        board.Cells[neighbor] = 0;
        second();
        Require(host.transform.position == approach && !gear.Loaded && !actor.AppliedFoam &&
            actor.SprayNumber == 2 && trip.Phase == WardenPhase.Returning &&
            !actor.TryPrepareApplication(out _, out _), "Two shots must spend exactly one primed tank in place");
        Debug.Log("BENCH Warden followed foam with water from the same stop");
    }

    public void Dispose()
    {
        movement.Dispose();
        UnityEngine.Object.DestroyImmediate(host);
        UnityEngine.Object.DestroyImmediate(building);
    }

    private sealed class Board : IGpuFireSimulator, ITimberbornCellFieldReader, ITimberbornTransportFieldReader, IWildfireReleaseSettingsStore
    {
        internal static readonly FireGrid Grid = new(9, 9, 5);
        internal readonly ushort[] Cells = new ushort[Grid.CellCount];
        public int Width => Grid.Width;
        public int Height => Grid.Height;
        public int Depth => Grid.Depth;
        public IReadOnlyList<ushort> ReadFireCells() => Cells;
        public IReadOnlyList<uint> ReadTransportFields() => new uint[Grid.CellCount];
        public string SourceName => "bench";
        public WildfireReleaseSettingReadResult ReadInt32(string key) => WildfireReleaseSettingReadResult.Missing();
        public void RegisterChange(FireSimChange change) => throw new NotSupportedException();
        public GpuFireStepResult Tick() => throw new NotSupportedException();
        public IDisposable Subscribe(IFireSimListener listener) => throw new NotSupportedException();

        internal FireSafetyField Field(NativeResourceCoordinator resources)
        {
            var runtime = Empty<TimberbornFireRuntime>();
            var init = new TimberbornRuntimeInitialization();
            init.Load();
            init.Update(() => Grid, () => true, _ => { });
            Set(runtime, "<Initialization>k__BackingField", init);
            Set(runtime, "_releaseSettings", new WildfireReleaseSettings(this));
            Set(runtime, "_resources", resources);
            Set(runtime, "_fireSystem", new TimberbornFireSystem(this));
            Set(runtime, "_observedCellsReader", this);
            Set(runtime, "_observedTransportReader", this);
            var navigation = (INavigationService)FormatterServices.GetUninitializedObject(typeof(INavigationService).Assembly
                .GetType("Timberborn.Navigation.NavigationService", true));
            return new FireSafetyField(runtime, navigation);
        }
    }
}
