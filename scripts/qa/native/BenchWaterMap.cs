using Timberborn.MapIndexSystem;
using Timberborn.BlockSystem;
using Timberborn.MapStateSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Supply the terrain and published water that the installed services read.
// The movement lane, shoreline survey and credit task share this setup.
internal sealed class BenchWaterMap
{
    internal readonly MapSize Size = new(null, null);
    internal readonly MapIndexService Indices;
    internal readonly ITerrainService Ground;
    internal readonly IBlockService Blocks;
    internal readonly IThreadSafeWaterMap Water;
    internal readonly bool[] Solids;
    internal readonly byte[] Counts;
    internal readonly ReadOnlyWaterColumn[] Columns;

    internal BenchWaterMap(Vector3Int size, int layers = 1)
    {
        Set(Size, "<TerrainSize>k__BackingField", size);
        Set(Size, "<TerrainSize2D>k__BackingField", new Vector2Int(size.x, size.y));
        Set(Size, "<TotalSize>k__BackingField", size);
        Blocks = WalkRig.EmptyBlocks(size);
        Indices = new MapIndexService(Size);
        Indices.Load();
        int stride = Indices.VerticalStride;
        Solids = new bool[stride * size.z];
        Array.Fill(Solids, true, 0, stride);
        var terrain = Empty<TerrainMap>();
        Set(terrain, "_mapSize", Size);
        Set(terrain, "_mapIndexService", Indices);
        Set(terrain, "_terrainVoxels", Solids);
        var service = typeof(ITerrainService).Assembly.GetType("Timberborn.TerrainSystem.TerrainService", true);
        Ground = (ITerrainService)Activator.CreateInstance(service, Size, terrain, null, Indices);
        var mapType = typeof(IThreadSafeWaterMap).Assembly.GetType("Timberborn.WaterSystem.ThreadSafeWaterMap", true);
        Water = (IThreadSafeWaterMap)Activator.CreateInstance(mapType, Indices, Ground, new WaterColumnRetriever(), null, null);
        Counts = new byte[stride];
        Columns = new ReadOnlyWaterColumn[stride * layers];
        Set(Water, "_threadSafeColumnCounts", Counts);
        Set(Water, "_threadSafeWaterColumns", Columns);
        Set(Water, "_verticalStride", stride);
    }
}
