using System.IO.Compression;
using System.Reflection;
using Wildfire.Core;
using System.Runtime.CompilerServices;
using static Wildfire.Timberborn.Tests.NativeTaskConfiguration;

namespace Wildfire.Timberborn.Tests;

public enum SoilPlan { Open, Ring, Gate, Corner, Tight, Cross, TightGate, TightCorner, Line }

public sealed class NativeSoilCycleTests
{
    [Theory]
    [InlineData(0, 40, SoilPlan.Open, 0)]
    [InlineData(1, 40, SoilPlan.Open, 13)]
    [InlineData(2, 40, SoilPlan.Open, 61)]
    [InlineData(3, 5, SoilPlan.Open, 5)]
    [InlineData(3, 15, SoilPlan.Open, 49)]
    [InlineData(3, 40, SoilPlan.Open, 137)]
    [InlineData(3, 40, SoilPlan.Ring, 9)]
    [InlineData(3, 40, SoilPlan.Gate, 46)]
    [InlineData(3, 40, SoilPlan.Corner, 42)]
    [InlineData(3, 40, SoilPlan.Tight, 1)]
    [InlineData(3, 40, SoilPlan.Cross, 133)]
    [InlineData(3, 40, SoilPlan.TightGate, 69)]
    [InlineData(3, 40, SoilPlan.TightCorner, 71)]
    [InlineData(3, 40, SoilPlan.Line, 118)]
    public void InstalledSimulationResumesPackedAshSoilAndThenRecovers(int strength, int duration, SoilPlan ring, int expectedPeak)
    {
        var first = new SoilPatch(ring: ring);
        var maps = new List<float[]>();
        void Capture((float Candidate, float Level)[] state)
        {
            var levels = state.Select(cell => cell.Level).ToArray();
            Assert.All(levels, level => Assert.InRange(level, 0f, 1f));
            maps.Add(levels);
        }
        Capture(first.State());
        for (int i = 0; i < duration; i++)
        {
            first.Step(strength);
            Capture(first.State());
        }
        Assert.Equal(strength > 0, first.Level > 0f);
        var second = new SoilPatch(first.Save(), ring);
        Assert.Equal(first.State(), second.State());
        for (int i = duration; i < 280; i++)
        {
            first.Step(0);
            second.Step(0);
            var state = first.State();
            Assert.Equal(state, second.State());
            Capture(state);
        }
        Assert.All(second.State(), pair => Assert.Equal((0f, 0f), pair));
        int peak = maps.Max(map => map.Count(level => level > 0));
        Assert.Equal(expectedPeak, peak);
        if (duration == 15) Assert.Equal(29, maps[duration].Count(level => level > 0));
        if (Environment.GetEnvironmentVariable("WILDFIRE_SOIL_TRACE") is { Length: > 0 } directory)
        {
            using var stream = new FileStream(Path.Combine(directory, $"soil-{strength}-{ring}-{duration}.json"), FileMode.CreateNew);
            System.Text.Json.JsonSerializer.Serialize(stream, new { blocked = first.BlockedCells, maps });
        }
    }
}

// Real simulator and packed singleton on a supplied flat, dry square.
// Only scheduling, the terrain and the incoming source history are supplied.
internal sealed class SoilPatch
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;
    private const string Soil = "SoilContaminationSystem.SoilContamination";
    private readonly object _simulator, _tasks, _sourceMap;
    private readonly FireGrid _grid = new(Size, Size, 2);
    private readonly int _center;
    private readonly int[] _indices;
    internal int[] BlockedCells { get; }
    private bool _working;
    internal const int Size = 17;
    internal float Level => Read(_center).Level;

    internal SoilPatch(object? saved = null, SoilPlan ring = SoilPlan.Open)
    {
        using var zip = ZipFile.OpenRead(Path.Combine(Native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
        var spec = ReadSpec(zip, "SoilContaminationSimulator", "Timberborn." + Soil + "SimulatorSpec");
        var tick = ReadSpec(zip, "TickTime", "Timberborn.TickSystem.TickTimeSpec");
        var time = Proxy("TickSystem.ITickService", method => method.Name == "get_TickIntervalInSeconds"
            ? Get(tick, "TickIntervalInSeconds") : throw new NotSupportedException(method.Name));
        var specs = Proxy("BlueprintSystem.ISpecService", method => method.Name == "GetSingleSpec" && method.ReturnType.IsInstanceOfType(spec)
            ? spec : throw new NotSupportedException(method.Name));
        var size = New("MapStateSystem.MapSize", null, null);
        Set(size, "_mapSizeSpec", ReadSpec(zip, "MapSize", "Timberborn.MapStateSystem.MapSizeSpec"));
        Call(size, "Initialize", Vector(Size, Size));
        var indices = New("MapIndexSystem.MapIndexService", size);
        Call(indices, "Load");
        int stride = (int)Get(indices, "VerticalStride");
        int Index(int x, int y) => (int)Call(indices, "CellToIndex", Vector(x, y));
        _center = Index(Size / 2, Size / 2);
        _indices = (from y in Enumerable.Range(0, Size) from x in Enumerable.Range(0, Size) select Index(x, y)).ToArray();
        var terrain = Terrain(stride);
        var water = Water(stride);
        var barriers = RuntimeHelpers.GetUninitializedObject(T("SoilBarrierSystem.SoilBarrierMap"));
        var mask = new bool[stride * 3];
        BlockedCells = Enumerable.Range(0, Size * Size).Where(cell => Blocked(ring, cell % Size - Size / 2, cell / Size - Size / 2)).ToArray();
        foreach (var cell in BlockedCells) mask[_indices[cell] + stride] = true;
        Set(barriers, "_contaminationBarriers", mask);
        Set(barriers, "_aboveMoistureBarriers", new bool[stride * 3]);
        var starter = New(Soil + "SimulationTaskStarter", null, indices, specs, New("WaterSystem.WaterColumnRetriever"), New("TerrainSystem.CeilingRetriever"), time);
        Call(starter, "Load");
        var ticks = Proxy("TickSystem.ITickableSingletonService", method => method.Name switch
        {
            "get_ParalleTicklIsFinished" => !_working,
            "get_IsStartingParallelTick" => _working,
            _ when method.Name.StartsWith("add_", StringComparison.Ordinal) => null,
            _ => throw new NotSupportedException(method.Name)
        });
        var world = saved ?? World();
        var loader = New("WorldPersistence.WorldSingletonLoader", Proxy("WorldPersistence.ISerializedWorldSupplier", _ => world));
        var terrainService = New("TerrainSystem.TerrainService", size, null, null, indices);
        _simulator = New(Soil + "Simulator", loader, indices, specs, New("PackedListSystem.FloatPackedListSerializer"),
            water, barriers, terrain, starter, null, terrainService, ticks, New("TickSystem.TickOnlyArrayService", ticks));
        Call(_simulator, "Load");
        _tasks = Activator.CreateInstance(Mod("Compatibility.TimberbornNativeSoilTasks"), Flags, null, [_simulator], null)!;
        _sourceMap = Activator.CreateInstance(Mod("Ash.TimberbornAshSoilSourceMap"), Flags, null,
            [indices, terrain, Field("Maximum")], null)!;
    }

    private object Terrain(int stride)
    {
        var columns = Array.CreateInstance(T("TerrainSystem.ReadOnlyTerrainColumn"), stride);
        var counts = new byte[stride];
        foreach (int index in _indices)
        {
            columns.SetValue(New("TerrainSystem.ReadOnlyTerrainColumn", 0, 1), index);
            counts[index] = 1;
        }
        var terrain = RuntimeHelpers.GetUninitializedObject(T("TerrainSystem.ThreadSafeColumnTerrainMap"));
        Set(terrain, "_columnCounts", counts);
        Set(terrain, "_terrainColumns", columns);
        Set(terrain, "_verticalStride", stride);
        Set(terrain, "<MaxColumnCount>k__BackingField", 1);
        return terrain;
    }

    private static object Water(int stride)
    {
        var counts = View(new byte[stride]);
        var columns = View(Array.CreateInstance(T("WaterSystem.ReadOnlyWaterColumn"), stride));
        return Proxy("WaterSystem.IThreadSafeWaterMap", method => method.Name switch
        {
            "get_ColumnCounts" => counts,
            "get_WaterColumns" => columns,
            _ => throw new NotSupportedException(method.Name)
        });
    }

    private static bool Blocked(SoilPlan plan, int x, int y)
    {
        int radius = Math.Max(Math.Abs(x), Math.Abs(y));
        return plan switch
        {
            SoilPlan.Open => false,
            SoilPlan.Ring => radius == 2,
            SoilPlan.Gate => radius == 2 && (x, y) != (2, 0),
            SoilPlan.Corner => radius == 2 && (x, y) != (2, 2),
            SoilPlan.Tight => radius == 1,
            SoilPlan.Cross => Math.Abs(x) + Math.Abs(y) == 1,
            SoilPlan.TightGate => radius == 1 && (x, y) != (1, 0),
            SoilPlan.TightCorner => radius == 1 && (x, y) != (1, 1),
            SoilPlan.Line => x == 2 && Math.Abs(y) <= 2,
            _ => throw new ArgumentOutOfRangeException(nameof(plan))
        };
    }

    private static object World()
    {
        var version = T("Versioning.Version").GetMethod("Create")!.Invoke(null, ["1.1.2.9-2ca4f6e-xsm"]);
        return New("WorldSerialization.SerializedWorld", version);
    }

    internal object Save()
    {
        var world = World();
        Call(_simulator, "Save", New("WorldPersistence.SingletonSaver", world));
        return world;
    }

    internal void Step(int strength)
    {
        _working = true;
        Call(Task("Preparation"), "Run");
        Rows("Counting");
        if (strength > 0)
        {
            var entry = Mod("Ash.TimberbornAshFieldEntry");
            var ash = Array.CreateInstance(entry, 1);
            var kind = Enum.Parse(Mod("Ash.TimberbornAshSourceKind"), "Tree");
            ash.SetValue(Activator.CreateInstance(entry, _grid.ToIndex(Size / 2, Size / 2, 1),
                WildfireAshQuality.Tainted, strength, kind, 1u, 1u, 2, 0, 0, false), 0);
            var values = Call(_sourceMap, "Capture", _grid, ash, Task("Barriers"));
            var step = Activator.CreateInstance(Mod("Ash.TimberbornAshSoilSourceStep"), Flags, null,
                [Task("Candidates"), Task("PreviousCandidates"), values, Field("SpreadingRate")], null)!;
            Call(step, "Run");
        }
        Rows("Publication");
        _working = false;
    }

    private void Rows(string stage)
    {
        var task = Task(stage);
        for (int y = 0; y < Size; y++) Call(task, "Run", y);
    }
    internal (float Candidate, float Level)[] State() => _indices.Select(Read).ToArray();
    private (float Candidate, float Level) Read(int index) => ((float, float))Call(_tasks, "ReadAtRest", index);
    private object Task(string field) => ((Delegate)Field(field)).DynamicInvoke()!;
    private object Field(string name) => _tasks.GetType().GetField(name, Flags)!.GetValue(_tasks)!;
    private static object Proxy(string name, Func<MethodInfo, object?> get) => NativePersistenceProxy.Create(T(name), (method, _) => get(method));
    private static Type Mod(string name) => Native.LoadMod().GetType("Wildfire.Timberborn." + name, true)!;
    private static Type T(string name) => Native.LoadNative("Timberborn." + name.Split('.')[0]).GetType("Timberborn." + name, true)!;
    private static object Vector(int x, int y) => Activator.CreateInstance(Native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector2Int")!, x, y)!;
    private static object View(Array data) => Activator.CreateInstance(T("Common.ReadOnlyArray`1").MakeGenericType(data.GetType().GetElementType()!), data)!;
    private static object New(string name, params object?[] args) => Activator.CreateInstance(T(name), Flags, null, args, null)!;
    private static object Get(object owner, string name) => owner.GetType().GetProperty(name, Flags)!.GetValue(owner)!;
    private static void Set(object owner, string name, object data) => owner.GetType().GetField(name, Flags)!.SetValue(owner, data);
    private static object Call(object owner, string name, params object[] args) => owner.GetType().GetMethods(Flags).Single(m =>
        m.Name == name && !m.IsGenericMethodDefinition && m.GetParameters().Length == args.Length).Invoke(owner, args)!;
}
