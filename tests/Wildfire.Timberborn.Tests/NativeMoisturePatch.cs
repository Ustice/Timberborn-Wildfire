using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

// One top surface per supplied tile. The native soil tasks run in the
// installed starter's order. Feed the water map separately before each tick.
internal sealed class NativeMoisturePatch
{
    private const string Soil = "SoilMoistureSystem.";

    private readonly int[] _indices;
    private readonly float[] _moisture, _evaporation;
    private readonly Array _columns;
    private readonly NativeTaskQueue _queue = new();
    private readonly object _starter;
    private readonly object[] _inputs;

    internal NativeMoisturePatch(int width, int[] heights)
    {
        int rows = heights.Length / width;
        if (rows * width != heights.Length) throw new ArgumentException(nameof(heights));
        var map = new NativeTaskMap(width, rows, "SoilMoistureSystem", "SoilMoistureSimulator");
        _indices = map.Cells;
        int count = map.Stride;
        var retriever = New("WaterSystem.WaterColumnRetriever");
        var ceiling = New("TerrainSystem.CeilingRetriever");
        _starter = New(Soil + "SoilMoistureSimulationTaskStarter", _queue.Scheduler, map.Indices, map.Specs, retriever, ceiling, map.Time);
        Call(_starter, "Load");
        var wetCounts = new byte[count];
        var terrainCounts = new byte[count];
        _columns = Array.CreateInstance(T("WaterSystem.ReadOnlyWaterColumn"), count);
        var terrain = Array.CreateInstance(T("TerrainSystem.ReadOnlyTerrainColumn"), count);
        for (int tile = 0; tile < heights.Length; tile++)
        {
            int i = _indices[tile], h = heights[tile];
            if (h > 0)
            {
                terrainCounts[i] = 1;
                terrain.SetValue(New("TerrainSystem.ReadOnlyTerrainColumn", 0, h), i);
            }
            wetCounts[i] = 1;
            var column = _columns.GetValue(i)!;
            Set(column, "<Ceiling>k__BackingField", checked((byte)map.Top));
            Set(column, "<Floor>k__BackingField", checked((byte)h));
            _columns.SetValue(column, i);
        }
        var barriers = View(new bool[count * map.Top]);
        var wc = View(wetCounts);
        var water = View(_columns);
        _moisture = new float[count];
        _evaporation = new float[count];
        _inputs = [new byte[count],new byte[count],_moisture,new bool[count],new float[count],_evaporation,
            barriers,barriers,wc,water,View(terrainCounts),View(terrain)];
    }

    internal float Moisture(int tile) => _moisture[_indices[tile]];
    internal float Evaporation(int tile) => _evaporation[_indices[tile]];
    internal void Water(int tile, float depth, float grade = 0)
    {
        int index = _indices[tile];
        var column = _columns.GetValue(index)!;
        Set(column, "<WaterDepth>k__BackingField", depth);
        Set(column, "<Contamination>k__BackingField", grade);
        _columns.SetValue(column, index);
    }
    internal void Step() => _queue.Schedule(_starter, "StartTask", _inputs);
}
