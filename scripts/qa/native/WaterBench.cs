using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Serialization;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Navigation;
using Timberborn.TemplateSystem;
using Timberborn.EntitySystem;
using Timberborn.SingletonSystem;
using Wildfire.Timberborn.FireResponse;
using Timberborn.TickSystem;
using Timberborn.WaterBuildings;
using Timberborn.WaterSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Follow the original worker request, water task, metered credit and save
// path. A new process supplies an equivalent column after each save.
internal sealed class WaterBench : ISingletonRepository, IDisposable
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly GameObject host = new("Intake");
    private readonly EntityComponent entity = Empty<EntityComponent>();
    private readonly Vector3Int coordinate = new(4, 5, 4);
    private readonly ITickableSingletonService scheduler;
    private readonly NativeResourceCoordinator resources = new();
    private readonly TimberbornWaterCreditBoundary boundary;
    private readonly TimberbornNaturalWaterSource source;
    private readonly WaterInputService credit;
    private readonly IWaterRemovalService changes;
    private readonly BenchColumn column;
    private float Clean => boundary.Contract.Buffer(source.Input).Clean;
    private object loadStage;

    private static object SingleEntry<T>(object entry) => ImmutableArray.Create((T)entry);

    internal NativeResourceCoordinator Resources => resources;
    internal BenchWaterMap World => column.Terrain;
    internal float RemainingWater => column.Depth + Clean;

    internal WaterBench(float depth, float contamination) : this(Guid.NewGuid(), depth, new Vector3Int(7, 6, 1))
    {
        column.Publish(contamination);
        boundary.PostLoad();
        Require(source.TryArmNewSource() && source.Ready, "Cannot arm pond");
    }

    internal (NaturalWaterSourceFactory Sources, NaturalWaterSourceShore Shore) Supply(
        EntityRegistry registry, INavigationService navigation) => Supply(registry, navigation, World.Blocks);

    private (NaturalWaterSourceFactory Sources, NaturalWaterSourceShore Shore) Supply(
        EntityRegistry registry, INavigationService navigation, IBlockService blocks)
    {
        registry.AddEntity(entity);
        var map = column.Terrain;
        var shore = new NaturalWaterSourceShore(map.Ground, map.Water, navigation, map.Size, boundary, blocks, map.Indices);
        var validator = new BlockValidator(blocks, new MatterBelowValidator(blocks, map.Ground, null), map.Ground, null);
        var sources = new NaturalWaterSourceFactory(new IntakeSpecs(), null, registry, null, shore, resources, null,
            boundary, validator, blocks);
        return (sources, shore);
    }

    // Match the one-tile footprint of Wildfire.NaturalWaterIntake. No
    // construction services are available during a settlement survey.
    private sealed class IntakeSpecs : ISpecService
    {
        private readonly Blueprint intake = new("Wildfire.NaturalWaterIntake", new ComponentSpec[] {
            new NaturalWaterIntakeSpec(),
            new BlockObjectSpec
            {
                Size = Vector3Int.one, Overridable = true,
                Blocks = ImmutableArray.Create(new BlockSpec { MatterBelow = MatterBelow.Ground, Occupations = BlockOccupations.Bottom })
            }
        }, ImmutableArray<Blueprint>.Empty);

        public T GetSingleSpec<T>() where T : ComponentSpec => intake.Specs.OfType<T>().Single();
        public IEnumerable<T> GetSpecs<T>() where T : ComponentSpec => throw new NotSupportedException();
        public Blueprint GetBlueprint(string path) => throw new NotSupportedException();
    }

    // A dry bank can still face a water tile that will reject an intake.
    // Use one real BlockService cell and keep the bank and depth unchanged.
    private static void SurveyBank()
    {
        using var pond = new WaterBench(.5f, 0);
        ShoreInputBench.CheckSharedBank(pond.boundary);
        var blocks = WalkRig.EmptyBlocks();
        var point = pond.coordinate;
        var array = blocks.GetType().GetField("_blocks", Private).GetValue(blocks);
        var cells = (Array)array.GetType().GetField("_values", Private).GetValue(array);
        var cell = cells.GetValue(point.x, point.y, point.z);
        SetState(cell, "_blockOccupations", "Bottom");
        cells.SetValue(cell, point.x, point.y, point.z);
        Require(blocks.AnyObjectAt(point), "Water tile was not occupied");

        var nav = new FlatNavigation();
        var supply = pond.Supply(new EntityRegistry(), nav, blocks);
        var field = new ResponseBoard().Field(pond.resources, nav);
        var crews = new FireBellMobilization(new FireBellRoster(), field, new WardenTargetSelector(field),
            supply.Sources, supply.Shore, pond.resources);
        var bell = new FireBellStation(crews);
        var access = Empty<Accessible>();
        Set(access, "_accesses", new List<Vector3> { new(1.5f, 1, .5f) });
        Set(bell, "<Access>k__BackingField", access);

        Vector3? Survey(bool blocked)
        {
            var survey = crews.SurveyBank(bell);
            Require(survey?.IntakeBlocked == blocked, "Wrong bank obstruction");
            return survey.Value.Pickup;
        }

        // This pond fits the small walk fixture. The volunteer can stand
        // exactly five tiles away even though the water is a sixth tile out.
        var start = new Vector3(1.5f, 1, 6.5f);
        var pending = new Dictionary<Vector3Int, int>();
        var bank = new Vector3(6.5f, 1, 6.5f);
        var edge = supply.Shore.Candidates(start, 5, pending).ToArray();
        Require(edge.Length == 1 && edge[0].Shore == bank && edge[0].Input == point &&
            supply.Sources.CanUseBank(point, bank), "Missed a reachable bank facing water outside the walking radius");
        Require(!supply.Shore.Candidates(start + Vector3.up, 5, pending).Any() &&
            !supply.Shore.Candidates(start + Vector3.left * .01f, 5, pending).Any(),
            "The extra water column extended a volunteer's walking range");
        pending[point] = 2;
        Require(!supply.Shore.Candidates(start, 5, pending).Any(), "Spent water already promised to other volunteers");

        var owner = pond.source;
        var working = Survey(false);
        Require(working.HasValue && supply.Sources.IsUsable(owner, working.Value), "Missed a working intake");
        owner.Refuse();
        var refused = Survey(true);
        Require(!supply.Sources.TryGetOrCreate(point, working.Value, out _), "Reused a refused intake");
        owner.DeleteEntity();
        var occupied = Survey(true);
        Require(!supply.Sources.TryGetOrCreate(point, working.Value, out _), "Offered occupied water");
        SetState(cell, "_blockOccupations", "None");
        cells.SetValue(cell, point.x, point.y, point.z);
        var open = Survey(false);
        Debug.Log($"BENCH bank survey working={working} refused={refused} occupied={occupied} open={open}");
        Require(!refused.HasValue && !occupied.HasValue && open == working && pond.RemainingWater == .5f &&
            pond.boundary.IntakeAt(point) == null, "Bank locator offered an unusable intake or changed supply");
    }

    private WaterBench(Guid id, float depth, Vector3Int? location = null)
    {
        if (location.HasValue) coordinate = location.Value;
        var water = typeof(IWaterService).Assembly;
        changes = (IWaterRemovalService)Activator.CreateInstance(water.GetType("Timberborn.WaterSystem.WaterChangeService", true));
        column = new BenchColumn(coordinate, depth, changes);
        credit = new WaterInputService(changes);
        var type = typeof(ITickableSingletonService).Assembly.GetType("Timberborn.TickSystem.TickableSingletonService", true);
        scheduler = (ITickableSingletonService)Activator.CreateInstance(type, this, null, null, null, null);
        var metered = type.GetNestedType("MeteredSingleton", BindingFlags.NonPublic);
        var slot = Activator.CreateInstance(metered, credit, null, false);
        var array = typeof(WaterBench).GetMethod(nameof(SingleEntry), BindingFlags.Static | BindingFlags.NonPublic)
            .MakeGenericMethod(metered).Invoke(null, new[] { slot });
        Set(scheduler, "_tickableSingletons", array);
        Set(scheduler, "<ParalleTicklIsFinished>k__BackingField", true);
        boundary = new TimberbornWaterCreditBoundary(credit, scheduler, this, resources);
        source = new TimberbornNaturalWaterSource(boundary);
        var block = Empty<BlockObject>();
        var state = FormatterServices.GetUninitializedObject(typeof(BlockObject).Assembly.GetType("Timberborn.BlockSystem.BlockObjectState", true));
        SetState(state, "_state", "Finished");
        Set(block, "_blockObjectState", state);
        var blocks = Empty<Blocks>();
        Set(blocks, "<Size>k__BackingField", Vector3Int.one);
        Set(block, "_blocks", blocks);
        Set(block, "<Coordinates>k__BackingField", coordinate);
        Set(block, "<AddedToService>k__BackingField", true);
        Set(entity, "<EntityId>k__BackingField", id);
        SetState(entity, "_entityState", "Initialized");
        BindWithLookups(host, new[] { typeof(NaturalWaterSourceQaSpec) }, entity,
            new TemplateSpec { TemplateName = "Wildfire.NaturalWaterIntake" }, block, NewInput(),
            new WaterInputSpec(), source, new NaturalWaterIntakeSpec());
        source.Awake();
        Require(boundary.Installed, "Expected exactly one scheduler entry");
    }

    private WaterInput NewInput()
    {
        var assembly = typeof(IWaterService).Assembly;
        var service = (IWaterService)Activator.CreateInstance(assembly.GetType("Timberborn.WaterSystem.WaterService", true),
            null, changes, null, null);
        var input = new WaterInput(service, column.Map, credit);
        var provider = FormatterServices.GetUninitializedObject(typeof(WaterInput).Assembly.GetType("Timberborn.WaterBuildings.WaterInputFixedCoordinates", true));
        Set(provider, "<Coordinates>k__BackingField", coordinate);
        Set(input, "_inputCoordinates", provider);
        input.OnEnterFinishedState();
        return input;
    }

    public IEnumerable<T> GetSingletons<T>() => new[] { loadStage }.OfType<T>();

    internal void DrainPond()
    {
        changes.GetType().GetMethod("EnqueueWaterChange").Invoke(changes, new object[] { coordinate, -column.Depth, 0f });
        column.Complete();
        Require(RemainingWater == 0, "Water remained after the pond drained");
    }

    internal void CompleteDemand()
    {
        column.Complete();
        scheduler.GetType().GetMethod("TickSingletons", Private).Invoke(scheduler, null);
        Debug.Log($"BENCH depth={column.Depth:R} clean={Clean:R}");
        resources.ThrowIfSaveUnsafe();
    }

    private void AwaitCredit(WaterCarrier carrier)
    {
        float before = Clean;
        Require(carrier.Fill(source) == NaturalWaterFillResult.AwaitingCredit && carrier.Stock == 0 &&
            carrier.Loads == 0 && Clean == before, "Demand spent water before credit");
    }

    private void Save(string file, WaterCarrier carrier)
    {
        var saved = new SerializedEntity(entity.EntityId, "Intake");
        var saver = new EntitySaver(saved);
        source.Input.Save(saver);
        source.Save(saver);
        WriteWorld(file, saved, carrier.Save());
        // The component serializer does not include the terrain water map.
        File.WriteAllBytes(file + ".depth", BitConverter.GetBytes(column.Depth));
    }

    private static float DepthAt(string file) => BitConverter.ToSingle(File.ReadAllBytes(file + ".depth"), 0);

    private static void ShortColumn()
    {
        using var shallow = new WaterBench(Guid.NewGuid(), .125f);
        shallow.boundary.PostLoad();
        Require(shallow.source.TryArmNewSource() && shallow.source.Ready, "Cannot arm shallow intake");
        using var carrier = new WaterCarrier(shallow.resources);
        shallow.AwaitCredit(carrier);
        shallow.CompleteDemand();
        Require(shallow.column.Depth == 0 && shallow.Clean == .125f && !shallow.source.HasCleanBucketCredit &&
            carrier.Stock == 0, "A partial withdrawal cannot fill a bucket");
    }

    private void Load(SerializedEntity saved)
    {
        loadStage = FormatterServices.GetUninitializedObject(typeof(EntityLoader).Assembly.GetType("Timberborn.WorldPersistence.WorldEntitiesLoader", true));
        var members = new List<InstantiatedSerializedEntity> { new(entity, saved) };
        Set(loadStage, "_instantiatedSerializedEntities", members);
        var loader = new EntityLoader(saved);
        source.Input.Load(loader);
        source.Load(loader);
        Require(!source.Armed, "Source armed before PostLoad");
        boundary.PostLoad();
        loadStage = null;
    }

    internal static void Run(string phase, string directory)
    {
        string first = Path.Combine(directory, "source.json"), second = Path.Combine(directory, "shared.json");
        if (phase == "save")
        {
            SurveyBank();
            ShortColumn();
            using var original = new WaterBench(Guid.NewGuid(), 1f);
            original.boundary.PostLoad();
            Require(original.source.TryArmNewSource() && original.source.Ready, "Cannot arm original");
            using var empty = new WaterCarrier(original.resources);
            original.AwaitCredit(empty);
            original.CompleteDemand();
            Require(original.source.HasCleanBucketCredit && original.Clean == 1f - original.column.Depth &&
                original.Clean >= .2f && original.Clean < .200001f && empty.Stock == 0,
                "One settled demand must cover one bucket without prefetching a second");
            original.CheckLookup();
            original.Save(first, empty);
            Debug.Log("BENCH intake credited");
            return;
        }
        string clean = Path.Combine(directory, "bucket.json");
        if (phase == "verify")
        {
            Verify(clean, false);
            Verify(second, true);
            return;
        }
        var world = ReadWorld(first);
        var saved = world.Entities().Single(e => e.TemplateName == "Intake");
        using var next = new WaterBench(saved.Id, DepthAt(first));
        next.Load(saved);
        next.CheckLookup();
        var source = next.source;
        using var carrier = new WaterCarrier(next.resources, world.Entities().Single(e => e.TemplateName == "Warden"));
        Require(carrier.Stock == 0, "Water created on load");
        Require(source.Ready && source.HasCleanBucketCredit && next.Clean == 1f - next.column.Depth, "Lost ownership or changed volume after native save");
        next.column.Publish(.5f);
        Require(carrier.Fill(source) == NaturalWaterFillResult.Unavailable && carrier.Stock == 0 &&
            carrier.Loads == 0 && next.Clean == 1f - next.column.Depth, "Contaminated intake allowed a fill");
        next.column.Publish();
        Require(carrier.Fill(source) == NaturalWaterFillResult.Filled && carrier.Stock == 1 && carrier.Loads == 1 &&
            !source.HasCleanBucketCredit, "Failed to debit one full bucket");
        Require(carrier.Fill(source) == NaturalWaterFillResult.Unavailable && carrier.Stock == 1 && carrier.Loads == 1,
            "Full bucket filled twice");
        Debug.Log("BENCH one restored credit filled one bucket");
        Require(next.Clean == (1f - next.column.Depth) - .2f, "Remainder changed");
        using var secondCarrier = new WaterCarrier(next.resources);
        next.Save(clean, carrier);
        next.AwaitCredit(secondCarrier);
        var other = next.NewInput();
        next.CompleteDemand();
        Require(next.boundary.Contract.Buffer(other).Clean > 0 && next.Clean >= .2f, "Expected shared native receipt");
        other.OnExitFinishedState();
        Require(source.Tainted && !source.Ready && !source.HasCleanBucketCredit, "Shared credit still usable");
        Require(secondCarrier.Fill(source) == NaturalWaterFillResult.Unavailable && secondCarrier.Stock == 0 &&
            secondCarrier.Loads == 0, "Ambiguous refill touched the bucket");
        next.Save(second, carrier);
        Debug.Log("BENCH shared credit refused");
    }

    private void CheckLookup()
    {
        Require(ReferenceEquals(boundary.IntakeAt(coordinate), source) &&
            boundary.IntakeAt(coordinate + Vector3Int.forward) is null,
            "Lost the original intake or matched one at another height");
    }

    private static void Verify(string file, bool shared)
    {
        var world = ReadWorld(file);
        var saved = world.Entities().Single(e => e.TemplateName == "Intake");
        using var next = new WaterBench(saved.Id, DepthAt(file));
        next.Load(saved);
        next.CheckLookup();
        var source = next.source;
        using var loaded = new WaterCarrier(next.resources, world.Entities().Single(e => e.TemplateName == "Warden"));
        Require(loaded.Stock == 1 && loaded.Loads == 0, "Bucket did not survive reload");
        if (shared)
        {
            Require(source.Tainted && !source.Armed && !source.TryArmNewSource() && !source.HasCleanBucketCredit,
                "Reload laundered shared water");
            source.DeleteEntity();
            Require(next.boundary.IntakeAt(next.coordinate) is null, "Deleted intake still owns a column");
            Debug.Log("BENCH ambiguous intake still refused after reload");
            return;
        }
        Require(source.Ready && !source.HasCleanBucketCredit && next.Clean == (1f - next.column.Depth) - .2f &&
            next.column.Depth + next.Clean + .2f == 1f, "Clean column, buffer and cargo did not balance");
        using var waiting = new WaterCarrier(next.resources);
        next.AwaitCredit(waiting);
        Debug.Log($"BENCH reloaded depth={next.column.Depth:R} clean={next.Clean:R} bucket={loaded.Stock}");
    }

    public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
}
