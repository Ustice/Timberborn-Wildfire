using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.TerrainSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class ShoreInputBench
{
    internal static void Run()
    {
        var size = new MapSize(null, null);
        Set(size, "<TerrainSize>k__BackingField", new Vector3Int(37, 35, 32));
        Set(size, "<TerrainSize2D>k__BackingField", new Vector2Int(37, 35));
        var indices = new MapIndexService(size);
        indices.Load();
        var stride = indices.VerticalStride;
        var solids = new bool[stride * 32];
        Array.Fill(solids, true, 0, stride);
        var terrain = Empty<TerrainMap>();
        Set(terrain, "_mapSize", size);
        Set(terrain, "_mapIndexService", indices);
        Set(terrain, "_terrainVoxels", solids);
        var service = typeof(ITerrainService).Assembly.GetType("Timberborn.TerrainSystem.TerrainService", true);
        var ground = (ITerrainService)Activator.CreateInstance(service, size, terrain, null, indices);
        var counts = new byte[stride];
        var columns = new ReadOnlyWaterColumn[stride * 3];
        var mapType = typeof(IThreadSafeWaterMap).Assembly.GetType("Timberborn.WaterSystem.ThreadSafeWaterMap", true);
        var water = (IThreadSafeWaterMap)Activator.CreateInstance(mapType, indices, ground, new WaterColumnRetriever(), null, null);
        Set(water, "_threadSafeColumnCounts", counts);
        Set(water, "_threadSafeWaterColumns", columns);
        Set(water, "_verticalStride", stride);
        var shore = new NaturalWaterSourceShore(ground, water, null, size, null, null, indices);
        var origin = new Vector3(18.5f, 1, 17.5f);
        const int range = FireBellStation.ResponseRange;
        var dry = new Vector3Int(17, 14, 1);
        var shared = new Vector3Int(18, 14, 4);
        var credits = new Dictionary<Vector3Int, float>();
        var pending = new Dictionary<Vector3Int, int>();
        var dryColumn = Column(1, 32, 0);
        var pond = Column(1, 32, .45f);
        Array.Fill(counts, (byte)1);
        Array.Fill(columns, dryColumn, 0, stride);
        for (int i = 0; i < stride; i += 11) columns[i] = pond;
        columns[indices.CellToIndex(new(17, 14))] = dryColumn;
        int stacked = indices.CellToIndex(new(18, 14));
        solids[stacked + 3 * stride] = true;
        // A cleared slot can remain within the published count after excavation.
        counts[indices.CellToIndex(new(17, 14))] = 2;
        counts[stacked] = 3;
        columns[stacked] = Column(1, 3, .45f);
        columns[stacked + stride] = Column(4, 6, .25f);
        // A water snapshot can still cover a removed ledge.
        columns[stacked + 2 * stride] = Column(7, 32, .45f);

        IEnumerable<Vector3Int> Published() => shore.Inputs(origin, range, .2f, credits, pending);
        IEnumerable<Vector3Int> Surfaces()
        {
            for (int x = (int)origin.x - range; x <= (int)origin.x + range; x++)
            for (int y = (int)origin.z - range; y <= (int)origin.z + range; y++)
            foreach (var input in ground.GetAllHeightsInCell(new(x, y)))
            {
                credits.TryGetValue(input, out float credit);
                float depth = water.CellIsUnderwater(input) ? water.WaterDepth(input) : 0;
                if (depth == 0 && credit == 0) continue;
                pending.TryGetValue(input, out int ahead);
                if (WaterPickupSearch.CanFill(depth, credit, .2f, ahead) &&
                    water.TryGetColumnFloor(input, out int floor) && floor == input.z)
                    yield return input;
            }
        }
        Require(Surfaces().SequenceEqual(Published()) && Published().Contains(shared) && !Published().Contains(dry),
            "Changed a wet intake or its order");
        credits[dry] = .2f;
        pending[shared] = 1;
        Require(Surfaces().SequenceEqual(Published()) && !Published().Contains(shared) && Published().Contains(dry),
            "Missed dry credit or ignored a competing pickup");
        Debug.Log($"BENCH shoreline {Published().Count()} inputs, surfaces {Time(Surfaces)} us, columns {Time(Published)} us");
        solids[stacked + 3 * stride] = false;
        pending.Clear();
        credits.Clear();
        Require(Surfaces().SequenceEqual(Published()) && !Published().Contains(shared) && !Published().Contains(dry),
            "Retained a removed ledge or spent credit");
    }

    private static long Time(Func<IEnumerable<Vector3Int>> read)
    {
        var samples = new long[31];
        int expected = read().Count();
        for (int i = 0; i < samples.Length; i++)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            int count = read().Count();
            samples[i] = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000000 /
                System.Diagnostics.Stopwatch.Frequency;
            Require(count == expected, "Intake count changed");
        }
        Array.Sort(samples);
        return samples[samples.Length / 2];
    }

    private static ReadOnlyWaterColumn Column(byte floor, byte ceiling, float depth)
    {
        object column = default(ReadOnlyWaterColumn);
        Set(column, "<Floor>k__BackingField", floor);
        Set(column, "<Ceiling>k__BackingField", ceiling);
        Set(column, "<WaterDepth>k__BackingField", depth);
        return (ReadOnlyWaterColumn)column;
    }
}
