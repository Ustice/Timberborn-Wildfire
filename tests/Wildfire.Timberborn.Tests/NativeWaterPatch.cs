using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

// A single water column above each supplied floor. No external sources.
// The real two fluid substeps run before the queued additions each tick.
internal sealed class NativeWaterPatch
{
    private readonly NativeTaskQueue _queue = new();
    private readonly object _starter, _changes = New("WaterSystem.WaterChangeService");
    private readonly object[] _inputs;
    private readonly Array _columns;
    private readonly int[] _indices;
    private readonly float[] _evaporation;
    private readonly object[] _coordinates;

    internal NativeWaterPatch(int width, int[] floors)
    {
        var map = new NativeTaskMap(width, floors.Length / width, "WaterSystem", "WaterSimulator");
        _indices = map.Cells;
        int count = map.Stride;
        var pressure = New("WaterSystem.WaterOverflowCalculator", map.Indices, map.Specs);
        Call(pressure, "Load");
        var limits = New("WaterSystem.FlowLimiterService", map.Indices);
        Call(limits, "Load");
        _starter = New("WaterSystem.WaterSimulationTaskStarter", _queue.Scheduler, map.Indices, map.Specs,
            New("WaterSystem.FlowLimitCalculator", map.Indices), New("WaterSystem.WaterFlowRetriever"),
            New("WaterSystem.WaterDepthSetter", pressure), New("WaterSystem.MutableWaterColumnRetriever"), map.Time);
        Call(_starter, "Load");
        var sources = New("WaterSystem.WaterSourceRegistry");
        Array Buffer(string name) => Array.CreateInstance(T("WaterSystem." + name), count);
        Array Lists(string name)
        {
            var type = typeof(List<>).MakeGenericType(T("WaterSystem." + name));
            var result = Array.CreateInstance(type, count);
            for (int i = 0; i < count; i++) result.SetValue(Activator.CreateInstance(type), i);
            return result;
        }
        _columns = Buffer("WaterColumn");
        _coordinates = new object[floors.Length];
        var counts = new byte[count];
        var vector = Native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int", true)!;
        for (int i = 0; i < floors.Length; i++)
        {
            counts[_indices[i]] = 1;
            _columns.SetValue(New("WaterSystem.WaterColumn", floors[i], map.Top), _indices[i]);
            _coordinates[i] = Activator.CreateInstance(vector, i % width, i / width, floors[i])!;
        }
        _evaporation = new float[count];
        _inputs = [Lists("DirectedFlow"),Buffer("WaterFlow"),_columns,Buffer("ColumnOutflows"),new float[count],
            Buffer("Diffusions"),new byte[count],Lists("TargetedDiffusion"),Field(_changes,"RemovedWaterUnsafe"),
            View(counts),Get(limits,"LimitedDirections"),Get(limits,"HeightLimits"),Get(limits,"InflowLimits"),
            View(_evaporation),Get(sources,"ThreadSafeWaterSources"),Get(_changes,"ThreadSafeWaterChanges")];
    }

    internal void Add(int tile, float depth) => Call(_changes, "EnqueueWaterChange", _coordinates[tile], depth, 0f);
    internal float Depth(int tile)
    {
        var column = _columns.GetValue(_indices[tile])!;
        return (float)Field(column, "WaterDepth");
    }
    internal void Step(NativeMoisturePatch soil)
    {
        for (int i = 0; i < _indices.Length; i++) _evaporation[_indices[i]] = soil.Evaporation(i);
        Call(_changes, "Tick");
        _queue.Schedule(_starter, "Simulate", _inputs);
    }
}
