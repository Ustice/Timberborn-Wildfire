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
        var map = new BenchWaterMap(new Vector3Int(37, 35, 32), layers: 3);
        var indices = map.Indices;
        int stride = indices.VerticalStride;
        var solids = map.Solids;
        var ground = map.Ground;
        var counts = map.Counts;
        var columns = map.Columns;
        var water = map.Water;
        var shore = new NaturalWaterSourceShore(ground, water, null, map.Size, null, null, indices);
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
            for (int x = 0; x < map.Size.TerrainSize.x; x++)
            for (int y = 0; y < map.Size.TerrainSize.y; y++)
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
        // Compare against a full terrain walk without sharing the row bounds.
        // Only inputs with a cardinal bank in horizontal range can be used.
        bool InReach(Vector3Int input)
        {
            float dx = input.x + .5f - origin.x, dy = input.y + .5f - origin.z;
            bool Inside(float x, float y) => x * x + y * y <= range * range;
            return Inside(dx + 1, dy) || Inside(dx - 1, dy) || Inside(dx, dy + 1) || Inside(dx, dy - 1);
        }
        bool Matches() => Surfaces().Where(InReach).SequenceEqual(Published().Where(InReach));

        Require(Matches() && Published().Contains(shared) && !Published().Contains(dry),
            "Changed a wet intake or its order");
        credits[dry] = .2f;
        pending[shared] = 1;
        Require(Matches() && !Published().Contains(shared) && Published().Contains(dry),
            "Missed dry credit or ignored a competing pickup");
        Debug.Log($"BENCH shoreline {Published().Count()} inputs, surfaces {Time(Surfaces)} us, columns {Time(Published)} us");
        solids[stacked + 3 * stride] = false;
        pending.Clear();
        credits.Clear();
        Require(Matches() && !Published().Contains(shared) && !Published().Contains(dry),
            "Retained a removed ledge or spent credit");

        // Every column can now fill a bucket. Include banks at exactly 16
        // tiles facing water one step beyond the old search square.
        Array.Fill(counts, (byte)1);
        Array.Fill(columns, pond, 0, stride);
        Require(Matches() && Published().Contains(new(1, 17, 1)) && Published().Contains(new(35, 17, 1)) &&
            Published().Contains(new(18, 0, 1)) && Published().Contains(new(18, 34, 1)),
            "Water beyond a cardinal edge disappeared");
        foreach (var start in new[] { new Vector3(.5f, 1, .5f), new Vector3(36.75f, 1, 34.125f),
            new Vector3(17, 1, 16), new Vector3(18.49f, 1, 17.51f) })
        {
            origin = start;
            Require(Matches(), "Moving a volunteer changed the reachable intake order");
        }
    }

    internal static void CheckSharedBank(TimberbornWaterCreditBoundary boundary)
    {
        CheckStackedBanks(boundary);
        // Only the small patch around the pickup needs a walkable surface.
        var map = new BenchWaterMap(new Vector3Int(20, 9, 6));
        var shore = new NaturalWaterSourceShore(map.Ground, map.Water, new FlatNavigation(),
            map.Size, boundary, WalkRig.EmptyBlocks(), map.Indices);
        Array.Fill(map.Counts, (byte)1);
        var dry = Column(1, 6, 0);
        var wet = Column(1, 6, .5f);
        Array.Fill(map.Columns, dry);
        int Cell(int x, int y) => map.Indices.CellToIndex(new(x, y));
        var west = new Vector3Int(1, 4, 1);
        var north = new Vector3Int(2, 5, 1);
        var bank = new Vector3(2.5f, 1, 4.5f);
        var start = new Vector3(18.5f, 1, 4.5f);
        var pending = new Dictionary<Vector3Int, int>();
        void Check(params Vector3Int[] expected)
        {
            var offered = shore.Candidates(start, FireBellStation.ResponseRange, pending);
            Require(offered.Where(pair => pair.Shore == bank).Select(pair => pair.Input).SequenceEqual(expected),
                "A shared bank lost a clean intake or kept a stale one");
        }

        map.Columns[Cell(1, 4)] = wet;
        map.Columns[Cell(2, 5)] = wet;
        Check(west, north);
        pending[west] = 2;
        Check(north);
        pending.Clear();
        map.Columns[Cell(2, 4)] = Column(1, 6, .1f);
        Check();
        map.Columns[Cell(2, 4)] = dry;
        map.Columns[Cell(1, 4)] = Column(1, 6, .5f, .25f);
        Check(north);
        map.Columns[Cell(1, 4)] = wet;
        Check(west, north);
    }

    // Two paths share an edge. The bottom one floods as the reservoir
    // rises. A ceiling over the pond can block just the upper path.
    private static void CheckStackedBanks(TimberbornWaterCreditBoundary boundary)
    {
        var map = new BenchWaterMap(new(9, 9, 5));
        var bank = new Vector3(2.5f, 1, 4.5f);
        var deck = bank + 3 * Vector3.up;
        var nav = new TerrainRoutes(map.Size.TotalSize).Connect(new[] { bank, bank + Vector3.left, deck, deck + Vector3.left });
        var shore = new NaturalWaterSourceShore(map.Ground, map.Water, nav, map.Size, boundary, WalkRig.EmptyBlocks(), map.Indices);
        Array.Fill(map.Counts, (byte)1);
        Array.Fill(map.Columns, Column(1, 5, 0));
        int pond = map.Indices.CellToIndex(new(3, 4));
        int edge = map.Indices.CellToIndex(new(2, 4));
        var input = new Vector3Int(3, 4, 1);
        var pending = new Dictionary<Vector3Int, int>();
        void Check(params Vector3[] expected)
        {
            var offered = shore.Candidates(bank, 4, pending).Where(p => p.Input == input);
            Require(offered.Select(p => p.Shore).SequenceEqual(expected) &&
                new[] { bank, deck }.All(p => shore.IsUsable(input, p) == expected.Contains(p)),
                "A stacked route disagreed with the pickup check");
        }
        map.Columns[pond] = Column(1, 5, .5f);
        Check(bank, deck);
        map.Columns[pond] = Column(1, 3, .5f);
        Check(bank);
        map.Columns[pond] = Column(1, 5, 3f);
        map.Columns[edge] = Column(1, 5, .5f);
        Check(deck);
        map.Columns[pond] = Column(1, 5, 3f, .25f);
        Check();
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

    private static ReadOnlyWaterColumn Column(byte floor, byte ceiling, float depth, float contamination = 0)
    {
        object column = default(ReadOnlyWaterColumn);
        Set(column, "<Floor>k__BackingField", floor);
        Set(column, "<Ceiling>k__BackingField", ceiling);
        Set(column, "<WaterDepth>k__BackingField", depth);
        Set(column, "<Contamination>k__BackingField", contamination);
        return (ReadOnlyWaterColumn)column;
    }
}
