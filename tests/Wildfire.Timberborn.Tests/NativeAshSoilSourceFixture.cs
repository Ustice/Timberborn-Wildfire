using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

// Actual installed preparation/counting/equalization tasks, supplied native column storage.
internal sealed class NativeAshSoilSourceFixture
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly NativeManagedTestContext _native = NativeManagedTestContext.ProxyContracts;
    internal readonly float[] Candidates = new float[30], Previous = new float[30], Levels = new float[30];
    internal readonly bool[] Changed = new bool[30], Barriers = new bool[60];
    private readonly object _tasks;
    internal readonly object Simulator;
    internal NativeAshSoilSourceFixture()
    {
        object simulator = New("SoilContaminationSystem", "SoilContaminationSimulator");
        Simulator = simulator;
        object starter = New("SoilContaminationSystem", "SoilContaminationSimulationTaskStarter");
        var ticks = NativePersistenceProxy.Create(T("TickSystem", "ITickableSingletonService"), (m, _) => m.Name switch
        { "get_ParalleTicklIsFinished" => false, "get_IsStartingParallelTick" => true, _ => throw new NotSupportedException(m.Name) });
        var arrays = Activator.CreateInstance(T("TickSystem", "TickOnlyArrayService"), ticks)!;
        foreach (var (name, array) in new (string, Array)[] { ("_contaminationCandidates", Candidates), ("_lastTickContaminationCandidates", Previous),
            ("_contaminationLevels", Levels), ("_contaminationsChangedLastTick", Changed) })
        {
            var storage = Activator.CreateInstance(T("TickSystem", "TickOnlyArray`1").MakeGenericType(array.GetType().GetElementType()!), array.Length, arrays)!;
            Set(storage, "_array", array); Set(simulator, name, storage);
        }
        Set(starter, "_mapSize", Activator.CreateInstance(_native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int")!, 3, 1, 4));
        Set(starter, "_stride", 5); Set(starter, "_verticalStride", 15);
        foreach (var (name, value) in new[] { ("_maximumSoilContamination", .9f), ("_regularSpreadCost", .2f), ("_diagonalSpreadCost", .3f),
            ("_contaminationDecayRate", .05f), ("_contaminationSpreadingRate", .2f), ("_minimumWaterContamination", .1f),
            ("_contaminationScaler", 1f / .9f), ("_verticalCostModifier", .2f), ("_contaminationThreshold", .1f),
            ("_contaminationPositiveEqualizationRate", .1f), ("_contaminationNegativeEqualizationRate", .1f) }) Set(starter, name, value);
        Set(starter, "_waterColumnRetriever", New("WaterSystem", "WaterColumnRetriever"));
        Set(starter, "_ceilingRetriever", New("TerrainSystem", "CeilingRetriever"));
        Set(simulator, "_soilContaminationSimulationTaskStarter", starter);
        var terrain = Array.CreateInstance(T("TerrainSystem", "ReadOnlyTerrainColumn"), 30);
        byte[] counts = new byte[15];
        foreach (int index in new[] { 6, 7, 8 }) { counts[index] = 1; terrain.SetValue(Activator.CreateInstance(terrain.GetType().GetElementType()!, 0, 1), index); }
        counts[6] = 2; terrain.SetValue(Activator.CreateInstance(terrain.GetType().GetElementType()!, 2, 3), 21);
        Set(simulator, "_threadSafeColumnTerrainMap", Map("TerrainSystem", "IThreadSafeColumnTerrainMap", counts, terrain, "TerrainColumns"));
        Set(simulator, "_threadSafeWaterMap", Map("WaterSystem", "IThreadSafeWaterMap", new byte[15],
            Array.CreateInstance(T("WaterSystem", "ReadOnlyWaterColumn"), 30), "WaterColumns"));
        var barriers = New("SoilBarrierSystem", "SoilBarrierMap");
        Set(barriers, "_contaminationBarriers", Barriers); Set(barriers, "_aboveMoistureBarriers", new bool[60]);
        Set(simulator, "_soilBarrierMap", barriers);
        _tasks = Activator.CreateInstance(Mod("Compatibility.TimberbornNativeSoilTasks"), Flags, null, [simulator], null)!;
    }

    private object Map(string assembly, string type, byte[] counts, Array columns, string property) =>
        NativePersistenceProxy.Create(T(assembly, type), (method, _) => method.Name == "get_ColumnCounts" ? ReadOnly(counts) :
            method.Name == "get_" + property ? ReadOnly(columns) : throw new NotSupportedException(method.Name));
    private object ReadOnly(Array array) => Activator.CreateInstance(T("Common", "ReadOnlyArray`1").MakeGenericType(array.GetType().GetElementType()!), array)!;
    internal void Step(params (int Column, float Strength)[] sources)
    {
        RunTask("Preparation"); RunTask("Counting", 0);
        var sourceType = Mod("Ash.TimberbornAshSoilSource");
        var values = Array.CreateInstance(sourceType, sources.Length);
        for (int i = 0; i < sources.Length; i++) values.SetValue(Activator.CreateInstance(sourceType, sources[i].Column, sources[i].Strength), i);
        var step = Activator.CreateInstance(Mod("Ash.TimberbornAshSoilSourceStep"), Flags, null, [Candidates, Previous, values, .2f], null)!;
        step.GetType().GetMethod("Run")!.Invoke(step, null);
        RunTask("Publication", 0);
    }
    private void RunTask(string field, params object[] args)
    {
        var task = ((Delegate)_tasks.GetType().GetField(field, Flags)!.GetValue(_tasks)!).DynamicInvoke()!;
        task.GetType().GetMethod("Run")!.Invoke(task, args);
    }
    private Type Mod(string name) => _native.LoadMod().GetType("Wildfire.Timberborn." + name)!;
    private Type T(string assembly, string name) => _native.LoadNative("Timberborn." + assembly).GetType("Timberborn." + assembly + "." + name)!;
    private object New(string assembly, string name) => RuntimeHelpers.GetUninitializedObject(T(assembly, name));
    private static void Set(object value, string field, object? data) => value.GetType().GetField(field, Flags)!.SetValue(value, data);
}
