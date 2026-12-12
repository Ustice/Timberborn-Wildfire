using System.Reflection;
using Timberborn.Common;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// A single unpressurized column. The task works on the native mutable array.
// Only the thread-safe snapshot is supplied here in lieu of a world update.
internal sealed class BenchColumn
{
    private readonly Array columns;
    private readonly int index;
    private readonly ReadOnlyWaterColumn[] snapshot;
    private readonly IWaterRemovalService changes;
    private readonly object task;
    internal readonly IThreadSafeWaterMap Map;
    internal float Depth => (float)columns.GetType().GetElementType().GetField("WaterDepth").GetValue(columns.GetValue(index));

    private static Type Native(string name) => typeof(IWaterService).Assembly.GetType("Timberborn.WaterSystem." + name, true);
    private static object New(string name, params object[] args) => Activator.CreateInstance(Native(name), args);

    internal BenchColumn(Vector3Int coordinate, float depth, IWaterRemovalService changes)
    {
        this.changes = changes;
        var size = new MapSize(null, null);
        Set(size, "<TerrainSize>k__BackingField", new Vector3Int(10, 10, 10));
        var indices = new MapIndexService(size);
        indices.Load();
        var terrain = Activator.CreateInstance(typeof(ITerrainService).Assembly.GetType("Timberborn.TerrainSystem.TerrainService", true), size, null, null, indices);
        Map = (IThreadSafeWaterMap)New("ThreadSafeWaterMap", indices, terrain, new WaterColumnRetriever(), null, null);
        index = indices.CellToIndex(new Vector2Int(coordinate.x, coordinate.y));
        var stride = indices.VerticalStride;
        var counts = new byte[stride];
        counts[index] = 1;
        snapshot = new ReadOnlyWaterColumn[stride];
        Set(Map, "_threadSafeColumnCounts", counts);
        Set(Map, "_threadSafeWaterColumns", snapshot);
        Set(Map, "_verticalStride", stride);

        columns = Array.CreateInstance(Native("WaterColumn"), stride);
        var column = New("WaterColumn", coordinate.z, 10);
        column.GetType().GetField("WaterDepth").SetValue(column, depth);
        column.GetType().GetField("OldWaterDepth").SetValue(column, depth);
        columns.SetValue(column, index);
        Publish();

        const float pressure = 8f;
        var calculator = new WaterOverflowCalculator(indices, null);
        Set(calculator, "_maxPressure", 11f);
        Set(calculator, "_overflowPressureFactorInverted", 1 / pressure);
        var receipts = changes.GetType().GetField("RemovedWaterUnsafe", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(changes);
        var pending = changes.GetType().GetProperty("ThreadSafeWaterChanges").GetValue(changes);
        task = New("UpdateWaterChangesTask", indices, New("WaterDepthSetter", calculator),
            New("MutableWaterColumnRetriever"), receipts, columns, new ReadOnlyArray<byte>(counts), pending, stride, pressure, 1f);
    }

    internal void Publish(float contamination = 0)
    {
        object column = default(ReadOnlyWaterColumn);
        Set(column, "<Floor>k__BackingField", columns.GetType().GetElementType().GetField("Floor").GetValue(columns.GetValue(index)));
        Set(column, "<Ceiling>k__BackingField", (byte)10);
        Set(column, "<WaterDepth>k__BackingField", Depth);
        Set(column, "<Contamination>k__BackingField", contamination);
        snapshot[index] = (ReadOnlyWaterColumn)column;
    }

    internal void Complete()
    {
        changes.GetType().GetMethod("Tick").Invoke(changes, null);
        task.GetType().GetMethod("Run").Invoke(task, null);
        Publish();
    }
}
