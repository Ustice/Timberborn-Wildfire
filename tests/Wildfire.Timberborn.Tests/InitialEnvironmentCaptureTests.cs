using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class InitialEnvironmentCaptureTests
{
    [Fact]
    public void MidCraterReloadDropsOnlyTheClearedWaterSlotAndKeepsTheUpperColumn()
    {
        var fixture = new NativeEnvironmentFixture();
        var upper = fixture.Capture().WaterColumns[1];
        fixture.ClearWaterSlot(4);
        Assert.Equal(upper, Assert.Single(fixture.Capture().WaterColumns));
        fixture.SetWaterDepth(4, .01f);
        var error = Assert.Throws<TargetInvocationException>(() => fixture.Capture());
        Assert.IsType<ArgumentException>(error.InnerException);
    }

    [Fact]
    public void WorldReleaseRejectsAnUnfinishedTerrainReadFromThePreviousWorld()
    {
        var fixture = new NativeEnvironmentFixture();
        fixture.TrackTerrain(true);
        var abandoned = fixture.Capture();
        fixture.ReleaseWorld();
        Assert.Empty(fixture.TerrainHandlers);
        fixture.TrackTerrain(true);

        var failed = Assert.Throws<TargetInvocationException>(() => fixture.VerifyCachedTerrain(abandoned));
        Assert.IsType<InvalidOperationException>(failed.InnerException);
        var current = fixture.Capture();
        Assert.Equal(1, fixture.TerrainColumnsRead);
        Assert.NotSame(fixture.NativeGeometry(abandoned), fixture.NativeGeometry(current));
        fixture.VerifyCachedTerrain(current);
        fixture.Capture();
        Assert.Equal(0, fixture.TerrainColumnsRead);
    }

    [Fact]
    public void PurePlanRejectsStaleReadsMissingTerrainEventsAndUnsettledTicks()
    {
        var fixture = new NativeEnvironmentFixture();
        fixture.TrackTerrain(true);
        var first = fixture.Capture();
        fixture.VerifyCachedTerrain(first);
        var next = fixture.Capture();
        Assert.Equal(0, fixture.TerrainColumnsRead);
        Assert.Throws<TargetInvocationException>(() => fixture.VerifyCachedTerrain(first));
        fixture.SolidVoxels[22] = true;
        Assert.Throws<TargetInvocationException>(() => fixture.VerifyCachedTerrain(next));
        var fresh = fixture.Capture();
        Assert.Equal(1, fixture.TerrainColumnsRead);
        fixture.VerifyCachedTerrain(fresh);
        fixture.TickFinished = false;
        Assert.Throws<TargetInvocationException>(() => fixture.VerifyCachedTerrain(fresh));
    }

    [Theory]
    [InlineData(0f, false)]
    [InlineData(.05f, true)]
    [InlineData(1f, true)]
    [InlineData(1.25f, true)]
    public void StackedWaterQueriesMatchCapturedColumns(float depth, bool touchesFloor)
    {
        var fixture = new NativeEnvironmentFixture();
        fixture.SetWaterDepth(4, depth);
        var capture = fixture.Capture();
        var lower = fixture.AtHeight(1);
        Assert.Equal(touchesFloor, lower.Underwater);
        Assert.Equal(depth > 1, fixture.AtHeight(2).Underwater);
        Assert.Equal(capture.WaterColumns[0].Depth, lower.Depth);
        Assert.Equal(0f, lower.Contamination);
        Assert.Equal((true, 1.5f, .8f), fixture.AtHeight(4));
        Assert.Equal(capture.WaterColumns[1].Depth, fixture.AtHeight(5).Depth);

        var projection = TimberbornInitialEnvironmentProjection.Project(capture);
        double Contact(int z) => projection.LiquidContacts.SingleOrDefault(c => c.CellIndex == z).OverlapDepth;
        Assert.Equal(Math.Min(1d, depth), Contact(1));
        Assert.Equal(Math.Max(0d, depth - 1d), Contact(2));
        Assert.Equal(0d, Contact(3)); // Solid separation between the columns.
        Assert.Equal(1d, Contact(4));
        Assert.Equal(.5d, Contact(5));
    }

    [Fact]
    public void RunningWorldCombinesRepeatedTerrainEditsAndStopsListeningOnReset()
    {
        var fixture = new NativeEnvironmentFixture();
        fixture.TrackTerrain(true);
        fixture.TrackTerrain(true);
        Assert.Single(fixture.TerrainHandlers);
        var first = fixture.Capture();
        Assert.Equal(1, fixture.TerrainColumnsRead);
        fixture.RequireUnchanged(first);
        fixture.SetWaterDepth(13, 2);
        var quiet = fixture.Capture();
        Assert.Equal(0, fixture.TerrainColumnsRead);
        Assert.Same(fixture.NativeGeometry(first), fixture.NativeGeometry(quiet));
        Assert.Equal(2, quiet.WaterColumns[1].Depth);
        fixture.RequireUnchanged(quiet);

        fixture.SolidVoxels[31] = false;
        fixture.NotifyTerrainChange();
        fixture.NotifyTerrainChange();
        var changed = fixture.Capture();
        Assert.Equal(1, fixture.TerrainColumnsRead);
        Assert.Equal(new[] { 0 }, changed.SolidVoxelIndices);
        Assert.Equal(new[] { 0, 3 }, first.SolidVoxelIndices);
        fixture.RequireUnchanged(changed);
        fixture.TrackTerrain(false);
        Assert.Empty(fixture.TerrainHandlers);
        fixture.SolidVoxels[31] = true;
        Assert.Equal(new[] { 0, 3 }, fixture.Capture().SolidVoxelIndices);
    }

    [Fact]
    public void RecyclingOneReadDoesNotOverwriteOtherRawWitnessesOrThePublishedFields()
    {
        var fixture = new NativeEnvironmentFixture();
        var first = fixture.Capture();
        var pending = fixture.Capture();
        fixture.RequireUnchanged(first);
        fixture.ReleaseRead(first);
        fixture.SetWaterDepth(13, 2);
        fixture.Moisture[13] = 7;
        var next = fixture.Capture();
        fixture.RequireUnchanged(next);
        Assert.Equal(2f, next.WaterColumns[1].Depth);
        Assert.Equal(7f, next.SoilSurfaces[1].Moisture);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(pending));
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(first));
        fixture.SetWaterDepth(13, 1.5f);
        fixture.Moisture[13] = 12;
        fixture.RequireUnchanged(first);
        fixture.RequireUnchanged(pending);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(next));
    }

    [Fact]
    public void MissingEventCannotCommitStaleTerrainOrPoisonNextCapture()
    {
        var fixture = new NativeEnvironmentFixture();
        fixture.TrackTerrain(true);
        fixture.RequireUnchanged(fixture.Capture());
        fixture.SolidVoxels[31] = false;
        // The independent diagnostic voxel scan can reject the stale geometry
        // during capture itself. Release builds reject it at final validation.
        var failure = Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(fixture.Capture()));
        Assert.Equal(0, fixture.TerrainColumnsRead);
        Assert.IsType<InvalidOperationException>(failure.InnerException);
        var fresh = fixture.Capture();
        Assert.Equal(1, fixture.TerrainColumnsRead);
        Assert.Equal(new[] { 0 }, fresh.SolidVoxelIndices);
        fixture.RequireUnchanged(fresh);
    }

    [Fact]
    public void ReusedTerrainKeepsChangingFieldsIndependentAndRecapturesEditedNativeGeometry()
    {
        var fixture = new NativeEnvironmentFixture();
        var first = fixture.Capture();
        fixture.Moisture[13] = 9;
        fixture.SetWaterDepth(13, 2);
        var second = fixture.Capture();
        Assert.Same(fixture.NativeGeometry(first), fixture.NativeGeometry(second));
        Assert.Equal(12, first.SoilSurfaces[1].Moisture);
        Assert.Equal(1.5f, first.WaterColumns[1].Depth);
        Assert.Equal(9, second.SoilSurfaces[1].Moisture);
        Assert.Equal(2, second.WaterColumns[1].Depth);
        fixture.RequireUnchanged(second);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(first));
        fixture.SolidVoxels[31] = false;
        var edited = fixture.Capture();
        Assert.NotSame(fixture.NativeGeometry(second), fixture.NativeGeometry(edited));
        Assert.Equal(new[] { 0 }, edited.SolidVoxelIndices);
        Assert.Equal(new[] { 0, 3 }, first.SolidVoxelIndices);
        fixture.RequireUnchanged(edited);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(second));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnchangedTerrainNeverBypassesValidationOfNewFieldValues(bool soil)
    {
        var fixture = new NativeEnvironmentFixture();
        fixture.Capture();
        if (soil) fixture.Moisture[13] = float.NaN;
        else fixture.SetWaterDepth(13, -1);
        var failure = Assert.Throws<TargetInvocationException>(() => fixture.Capture());
        Assert.IsType<ArgumentException>(failure.InnerException);
    }

    [Fact]
    public void AddingRockBelowAnUnchangedCeilingInvalidatesGeometryAndOldReads()
    {
        var fixture = new NativeEnvironmentFixture();
        var before = fixture.Capture();
        fixture.SolidVoxels[22] = true; // z2 under the existing z3 block, same exposed surfaces.
        var changed = fixture.Capture();
        Assert.Equal(new[] { 0, 2, 3 }, changed.SolidVoxelIndices);
        Assert.Equal(before.SoilSurfaces.ToArray(), changed.SoilSurfaces);
        Assert.False(before.SameMaterialBaseline(changed));
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(before));
        fixture.RequireUnchanged(changed);
        fixture.SolidVoxels[22] = false;
        fixture.RequireUnchanged(before);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(changed));
    }

    [Fact]
    public void ActualNativeStackedColumnMethodsPreserveDifferentSurfaceSoilAndSolidGeometry()
    {
        var fixture = new NativeEnvironmentFixture();
        var capture = fixture.Capture();
        Assert.Equal(new[] { 0, 3 }, capture.SolidVoxelIndices);
        Assert.Equal(new[] { 1, 4 }, capture.SoilSurfaces.Select(sample => sample.CellIndex));
        Assert.Equal(new[] { 4f, 12f }, capture.SoilSurfaces.Select(sample => sample.Moisture));
        Assert.Equal(new[] { 0f, .6f }, capture.SoilSurfaces.Select(sample => sample.Contamination));
        Assert.False(capture.SoilSurfaces[0].IsContaminated);
        Assert.True(capture.SoilSurfaces[1].IsContaminated);
        Assert.Equal(new[] { .25f, 1.5f }, capture.WaterColumns.Select(column => column.Depth));
        Assert.Equal(new[] { 0f, .8f }, capture.WaterColumns.Select(column => column.Contamination));
        Assert.Equal(new[] { 1, 4 }, capture.WaterColumns.Select(column => column.Floor));
        Assert.Equal(255, capture.WaterColumns[1].Ceiling); // Open native column ceiling is not a FireGrid cell.
    }

    [Fact]
    public void MissingElevatedColumnDoesNotFallBackToFirstColumnOrDrySoil()
    {
        var fixture = new NativeEnvironmentFixture();
        fixture.TerrainColumnCounts[4] = 1;
        var failure = Assert.Throws<TargetInvocationException>(() => fixture.Capture());
        Assert.IsType<InvalidOperationException>(failure.InnerException);
        Assert.Contains("no settled terrain-column index", failure.InnerException!.Message);
    }

    [Fact]
    public void CapturedViewsAreCopiedAndRevalidationRejectsAnyChangedEnvironment()
    {
        var fixture = new NativeEnvironmentFixture();
        var capture = fixture.Capture();
        fixture.Moisture[13] = 9;
        Assert.Equal(12, capture.SoilSurfaces[1].Moisture);
        var failure = Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(capture));
        Assert.Contains("changed during", failure.InnerException!.Message);
        fixture.Moisture[13] = 12;
        fixture.RequireUnchanged(capture);
        fixture.SolidVoxels[31] = false;
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(capture));
    }

    [Fact]
    public void FinalEnvironmentReadKeepsEachCheckpointIndependentAndRejectsRemovedColumns()
    {
        var fixture = new NativeEnvironmentFixture();
        var first = fixture.Capture();
        fixture.SetWaterDepth(13, 2);
        var second = fixture.Capture();
        fixture.RequireUnchanged(second);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(first));
        fixture.SetWaterDepth(13, 1.5f);
        fixture.RequireUnchanged(first);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(second));
        fixture.SetWaterColumnCount(1);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(first));
        fixture.SetWaterColumnCount(2);
        fixture.RequireUnchanged(first);
    }

    [Fact]
    public void CanonicalWaterValidationKeepsColumnsSeparateAfterSorting()
    {
        var grid = new FireGrid(2, 2, 6);
        TimberbornWaterColumnSample[] columns = [new(1, 1, 4, 255, 1, 0, 0), new(0, 0, 1, 5, 2, 0, 0),
            new(1, 1, 0, 4, 1, 0, 0), new(1, 0, 0, 255, 3, 0, 0)];
        var capture = new TimberbornInitialEnvironmentCapture(grid, [], [], columns);
        Assert.Equal(new[] { columns[1], columns[3], columns[2], columns[0] }, capture.WaterColumns);
        Assert.Throws<ArgumentException>(() => new TimberbornInitialEnvironmentCapture(grid, [], [],
            columns.Append(new(1, 1, 3, 5, 0, 0, 0))));
        Assert.Throws<ArgumentException>(() => new TimberbornInitialEnvironmentCapture(grid, [0],
            [new(4, 1, 0, true, false), new(4, 1, 0, true, false)], []));
    }

    [Fact]
    public void UnsettledNativeTickAndInvalidQuantitiesRejectCapture()
    {
        var fixture = new NativeEnvironmentFixture { TickFinished = false };
        Assert.Throws<TargetInvocationException>(() => fixture.Capture());
        fixture.TickFinished = true;
        fixture.Moisture[13] = float.NaN;
        Assert.Throws<TargetInvocationException>(() => fixture.Capture());
    }

    [Fact]
    public void NativeWaterDoesNotRequireSourceObjectsAndZeroDepthIsNotMissingData()
    {
        var fixture = new NativeEnvironmentFixture();
        fixture.SetWaterDepth(13, 0);
        var capture = fixture.Capture();
        var world = new TimberbornInitialWorldCapture(capture.Grid, [], [], [], capture);
        Assert.Empty(world.WaterSources);
        Assert.Equal(2, world.Environment.WaterColumns.Count);
        Assert.Equal(0, world.Environment.WaterColumns[1].Depth);
        fixture.SetWaterDepth(13, 2);
        Assert.Throws<TargetInvocationException>(() => fixture.RequireUnchanged(capture));
    }

    [Fact]
    public void MalformedEnvironmentCannotBeCombinedWithBodyCapture()
    {
        var grid = new FireGrid(1, 1, 6);
        Assert.Throws<ArgumentException>(() => new TimberbornInitialEnvironmentCapture(grid, [0, 0], [], []));
        Assert.Throws<ArgumentException>(() => new TimberbornInitialEnvironmentCapture(grid, [0], [new(0, 1, 0, true, false)], []));
        Assert.Throws<ArgumentException>(() => new TimberbornInitialEnvironmentCapture(grid, [], [], [new(0, 0, 1, 3, 0, 0, 0), new(0, 0, 2, 4, 0, 0, 0)]));
        Assert.Throws<ArgumentException>(() => new TimberbornInitialWorldCapture(new(2, 1, 6), [], [], [], new(grid, [], [], [])));
    }
}

/// <summary>Actual installed map/column/soil/water getters; only the tick boundary is a proxy. No GameObjects.</summary>
internal sealed class NativeEnvironmentFixture
{
    private static readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;
    private readonly object _provider, _water, _terrain;
    internal object NativeProvider => _provider;
    internal static NativeManagedTestContext Context => Native;
    private readonly Type _providerType;
    private readonly Dictionary<TimberbornInitialEnvironmentCapture, object> _captures = new();
    internal readonly byte[] TerrainColumnCounts = new byte[9];
    internal readonly float[] Moisture = new float[18];
    internal readonly bool[] SolidVoxels = new bool[54];
    internal bool TickFinished = true;

    internal NativeEnvironmentFixture()
    {
        var vector = Type("UnityEngine.CoreModule", "UnityEngine.Vector3Int");
        var size = New("Timberborn.MapStateSystem", "Timberborn.MapStateSystem.MapSize");
        Set(size, "<TerrainSize>k__BackingField", Activator.CreateInstance(vector, 1, 1, 6)!);
        Set(size, "<TerrainSize2D>k__BackingField", Activator.CreateInstance(Type("UnityEngine.CoreModule", "UnityEngine.Vector2Int"), 1, 1)!);
        var indices = New("Timberborn.MapIndexSystem", "Timberborn.MapIndexSystem.MapIndexService");
        Set(indices, "_mapSize", size); Set(indices, "<Stride>k__BackingField", 3); Set(indices, "<VerticalStride>k__BackingField", 9);
        var terrainMap = New("Timberborn.TerrainSystem", "Timberborn.TerrainSystem.TerrainMap");
        Set(terrainMap, "_mapSize", size); Set(terrainMap, "_mapIndexService", indices); Set(terrainMap, "_terrainVoxels", SolidVoxels);
        SolidVoxels[4] = true; SolidVoxels[31] = true; // Native margin index4; z3 adds3*9. FireGrid indices0/3.
        var terrain = _terrain = New("Timberborn.TerrainSystem", "Timberborn.TerrainSystem.TerrainService");
        Set(terrain, "_mapSize", size); Set(terrain, "_terrainMap", terrainMap);
        var columns = New("Timberborn.TerrainSystem", "Timberborn.TerrainSystem.ThreadSafeColumnTerrainMap");
        Set(columns, "_verticalStride", 9); Set(columns, "_columnCounts", TerrainColumnCounts); TerrainColumnCounts[4] = 2;
        var columnType = Type("Timberborn.TerrainSystem", "Timberborn.TerrainSystem.ReadOnlyTerrainColumn");
        var terrainColumns = Array.CreateInstance(columnType, 18);
        terrainColumns.SetValue(Activator.CreateInstance(columnType, 0, 1), 4);
        terrainColumns.SetValue(Activator.CreateInstance(columnType, 3, 4), 13);
        Set(columns, "_terrainColumns", terrainColumns);
        var moisture = New("Timberborn.SoilMoistureSystem", "Timberborn.SoilMoistureSystem.SoilMoistureService");
        Moisture[4] = 4; Moisture[13] = 12;
        Set(moisture, "_threadSafeMoistureLevels", Moisture); Set(moisture, "_mapIndexService", indices); Set(moisture, "_threadSafeColumnTerrainMap", columns);
        var contamination = New("Timberborn.SoilContaminationSystem", "Timberborn.SoilContaminationSystem.SoilContaminationService");
        var contaminationLevels = new float[18]; contaminationLevels[13] = .6f;
        Set(contamination, "_threadSafeContaminationLevels", contaminationLevels); Set(contamination, "_mapIndexService", indices); Set(contamination, "_threadSafeColumnTerrainMap", columns);
        _water = New("Timberborn.WaterSystem", "Timberborn.WaterSystem.ThreadSafeWaterMap");
        Set(_water, "_mapIndexService", indices);
        Set(_water, "_verticalStride", 9);
        Set(_water, "_terrainService", terrain);
        Set(_water, "_waterColumnRetriever", New("Timberborn.WaterSystem", "Timberborn.WaterSystem.WaterColumnRetriever"));
        var counts = new byte[9]; counts[4] = 2;
        Set(_water, "_threadSafeColumnCounts", counts); Set(_water, "<MaxColumnCount>k__BackingField", 2);
        var waterType = Type("Timberborn.WaterSystem", "Timberborn.WaterSystem.ReadOnlyWaterColumn");
        var waters = Array.CreateInstance(waterType, 18);
        foreach (var (index, floor, ceiling, depth, taint) in new[] { (4, 1, 3, .25f, 0f), (13, 4, 255, 1.5f, .8f) })
        {
            var value = Activator.CreateInstance(waterType)!;
            Set(value, "<Floor>k__BackingField", (byte)floor); Set(value, "<Ceiling>k__BackingField", (byte)ceiling);
            Set(value, "<WaterDepth>k__BackingField", depth); Set(value, "<Contamination>k__BackingField", taint);
            waters.SetValue(value, index);
        }
        Set(_water, "_threadSafeWaterColumns", waters);
        var ticks = NativePersistenceProxy.Create(Type("Timberborn.TickSystem", "Timberborn.TickSystem.ITickableSingletonService"),
            (method, _) => method.Name switch { "get_ParalleTicklIsFinished" => TickFinished, "get_IsStartingParallelTick" => false, _ => throw new NotSupportedException(method.Name) });
        _providerType = Native.LoadMod().GetType("Wildfire.Timberborn.Runtime.TimberbornInitialEnvironmentCaptureProvider")!;
        _provider = Activator.CreateInstance(_providerType, terrain, indices, columns, moisture, contamination, _water, ticks)!;
    }
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    internal int TerrainColumnsRead => (int)_providerType.GetProperty("TerrainColumnsRead", Private)!.GetValue(_provider)!;
    internal void ReleaseWorld() => _providerType.GetMethod("ReleaseWorld", Private)!.Invoke(_provider, null);
    internal void TrackTerrain(bool enabled) => _providerType.GetMethod("TrackTerrain", Private)!.Invoke(_provider, [enabled]);
    internal Delegate[] TerrainHandlers =>
        (_terrain.GetType().GetField("TerrainHeightChanged", Private)!.GetValue(_terrain) as Delegate)?.GetInvocationList() ?? [];
    internal void NotifyTerrainChange()
    {
        var point = Activator.CreateInstance(Type("UnityEngine.CoreModule", "UnityEngine.Vector2Int"), 0, 0)!;
        var change = Activator.CreateInstance(Type("Timberborn.TerrainSystem", "Timberborn.TerrainSystem.TerrainHeightChange"),
            point, 3, 4, false)!;
        var args = Activator.CreateInstance(Type("Timberborn.TerrainSystem", "Timberborn.TerrainSystem.TerrainHeightChangeEventArgs"), change)!;
        foreach (var handler in TerrainHandlers) handler.DynamicInvoke(_terrain, args);
    }

    internal TimberbornInitialEnvironmentCapture Capture()
    {
        var raw = _providerType.GetMethod("Capture")!.Invoke(_provider, [new FireGrid(1, 1, 6)])!;
        var soil = Values(raw, "SoilSurfaces").Select(v => new TimberbornSurfaceSoilSample(Get<int>(v, "CellIndex"), Get<float>(v, "Moisture"),
            Get<float>(v, "Contamination"), Get<bool>(v, "IsMoist"), Get<bool>(v, "IsContaminated")));
        var water = Values(raw, "WaterColumns").Select(v => new TimberbornWaterColumnSample(Get<int>(v, "X"), Get<int>(v, "Y"),
            Get<int>(v, "Floor"), Get<int>(v, "Ceiling"), Get<float>(v, "Depth"), Get<float>(v, "Contamination"), Get<float>(v, "Overflow")));
        var result = new TimberbornInitialEnvironmentCapture(new(1, 1, 6), Get<IEnumerable<int>>(raw, "SolidVoxelIndices"), soil, water);
        _captures.Add(result, raw); return result;
    }
    internal void ReleaseRead(TimberbornInitialEnvironmentCapture capture) =>
        _providerType.GetMethod("ReleaseRead", Private)!.Invoke(_provider, [_captures[capture]]);
    internal object NativeGeometry(TimberbornInitialEnvironmentCapture capture) => Get<object>(_captures[capture], "SolidVoxelIndices");
    internal void VerifyCachedTerrain(TimberbornInitialEnvironmentCapture capture) =>
        _providerType.GetMethod("VerifyCachedTerrain", Private)!.Invoke(_provider, [_captures[capture]]);
    internal void RequireUnchanged(TimberbornInitialEnvironmentCapture capture) => _providerType.GetMethod("RequireUnchanged")!.Invoke(_provider, [_captures[capture]]);
    private static IEnumerable<object> Values(object target, string name) => Get<System.Collections.IEnumerable>(target, name).Cast<object>();
    private static T Get<T>(object target, string name) => (T)target.GetType().GetProperty(name)!.GetValue(target)!;
    internal (bool Underwater, float Depth, float Contamination) AtHeight(int z)
    {
        var vector = Type("UnityEngine.CoreModule", "UnityEngine.Vector3Int");
        var cell = Activator.CreateInstance(vector, 0, 0, z)!;
        T Read<T>(string name) => (T)_water.GetType().GetMethod(name, [vector])!.Invoke(_water, [cell])!;
        return (Read<bool>("CellIsUnderwater"), Read<float>("WaterDepth"), Read<float>("ColumnContamination"));
    }

    internal void SetWaterColumnCount(byte count) =>
        ((byte[])_water.GetType().GetField("_threadSafeColumnCounts", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_water)!)[4] = count;

    private Array WaterSlots => (Array)_water.GetType().GetField("_threadSafeWaterColumns",
        BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_water)!;

    internal void ClearWaterSlot(int index) => WaterSlots.SetValue(null, index);

    internal void SetWaterDepth(int index, float depth)
    {
        var array = WaterSlots;
        var value = array.GetValue(index)!; Set(value, "<WaterDepth>k__BackingField", depth); array.SetValue(value, index);
    }
    private static Type Type(string assembly, string name) => Native.LoadNative(assembly).GetType(name)!;
    private static object New(string assembly, string name) => RuntimeHelpers.GetUninitializedObject(Type(assembly, name));
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.SetValue(target, value);
}
