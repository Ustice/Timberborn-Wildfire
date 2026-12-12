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

    private static IThreadSafeWaterMap CreateMap(int width, out MapIndexService indices, out byte[] counts, out ReadOnlyWaterColumn[] snapshot)
    {
        var size = new MapSize(null, null);
        Set(size, "<TerrainSize>k__BackingField", new Vector3Int(width, 10, 10));
        indices = new MapIndexService(size);
        indices.Load();
        var terrain = Activator.CreateInstance(typeof(ITerrainService).Assembly.GetType("Timberborn.TerrainSystem.TerrainService", true), size, null, null, indices);
        var map = (IThreadSafeWaterMap)New("ThreadSafeWaterMap", indices, terrain, new WaterColumnRetriever(), null, null);
        counts = new byte[indices.VerticalStride];
        snapshot = new ReadOnlyWaterColumn[indices.VerticalStride];
        Set(map, "_threadSafeColumnCounts", counts);
        Set(map, "_threadSafeWaterColumns", snapshot);
        Set(map, "_verticalStride", indices.VerticalStride);
        return map;
    }

    internal static IThreadSafeWaterMap DryLane()
    {
        var map = CreateMap(64, out _, out var counts, out var snapshot);
        object dry = default(ReadOnlyWaterColumn);
        Set(dry, "<Ceiling>k__BackingField", (byte)10);

        Array.Fill(counts, (byte)1);
        Array.Fill(snapshot, (ReadOnlyWaterColumn)dry);
        return map;
    }

    internal BenchColumn(Vector3Int coordinate, float depth, IWaterRemovalService changes)
    {
        this.changes = changes;
        Map = CreateMap(10, out var indices, out var counts, out snapshot);
        index = indices.CellToIndex(new Vector2Int(coordinate.x, coordinate.y));
        var stride = indices.VerticalStride;
        counts[index] = 1;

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
