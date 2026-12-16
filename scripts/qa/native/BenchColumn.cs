using System.Reflection;
using Timberborn.Common;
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
    private readonly IWaterRemovalService changes;
    private readonly object task;
    internal readonly BenchWaterMap Terrain = new(new Vector3Int(10, 10, 10));
    internal IThreadSafeWaterMap Map => Terrain.Water;
    internal float Depth => (float)columns.GetType().GetElementType().GetField("WaterDepth").GetValue(columns.GetValue(index));

    private static Type Native(string name) => typeof(IWaterService).Assembly.GetType("Timberborn.WaterSystem." + name, true);
    private static object New(string name, params object[] args) => Activator.CreateInstance(Native(name), args);

    internal static IThreadSafeWaterMap DryLane()
    {
        var map = new BenchWaterMap(new Vector3Int(64, 10, 10));
        object dry = default(ReadOnlyWaterColumn);
        Set(dry, "<Ceiling>k__BackingField", (byte)10);

        Array.Fill(map.Counts, (byte)1);
        Array.Fill(map.Columns, (ReadOnlyWaterColumn)dry);
        return map.Water;
    }

    internal BenchColumn(Vector3Int coordinate, float depth, IWaterRemovalService changes)
    {
        this.changes = changes;
        var indices = Terrain.Indices;
        var counts = Terrain.Counts;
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
        Terrain.Columns[index] = (ReadOnlyWaterColumn)column;
    }

    internal void Complete()
    {
        changes.GetType().GetMethod("Tick").Invoke(changes, null);
        task.GetType().GetMethod("Run").Invoke(task, null);
        Publish();
    }
}
