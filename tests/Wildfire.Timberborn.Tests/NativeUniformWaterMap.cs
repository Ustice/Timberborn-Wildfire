using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeWardenReturnFixture;

namespace Wildfire.Timberborn.Tests;

internal static class NativeUniformWaterMap
{
    internal static object Create(NativeManagedTestContext native, int width, int height, byte floor, float depth, float contamination)
    {
        object New(string name, params object?[] args)
        {
            var type = native.LoadNative(name[..name.LastIndexOf('.')]).GetType(name)!;
            return Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
        }

        var size = New("Timberborn.MapStateSystem.MapSize", null, null);
        Set(size, "<TerrainSize>k__BackingField", New("UnityEngine.Vector3Int", width, height, 8));
        var index = New("Timberborn.MapIndexSystem.MapIndexService", size);
        index.GetType().GetMethod("Load")!.Invoke(index, null);
        var terrain = New("Timberborn.TerrainSystem.TerrainService", size, null, null, index);
        var retriever = New("Timberborn.WaterSystem.WaterColumnRetriever");
        var map = New("Timberborn.WaterSystem.ThreadSafeWaterMap", index, terrain, retriever, null, null);
        var column = New("Timberborn.WaterSystem.ReadOnlyWaterColumn");
        Set(column, "<Floor>k__BackingField", floor);
        Set(column, "<Ceiling>k__BackingField", byte.MaxValue);
        Set(column, "<WaterDepth>k__BackingField", depth);
        Set(column, "<Contamination>k__BackingField", contamination);
        int count = (int)index.GetType().GetProperty("VerticalStride")!.GetValue(index)!;
        var columns = Array.CreateInstance(column.GetType(), count);
        for (int i = 0; i < count; i++) columns.SetValue(column, i);
        Set(map, "_verticalStride", count);
        Set(map, "_threadSafeColumnCounts", Enumerable.Repeat((byte)1, count).ToArray());
        Set(map, "_threadSafeWaterColumns", columns);
        return map;
    }
}
