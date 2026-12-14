using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeFieldOrderTests
{
    [Fact]
    public void OrderedAndUnorderedAdditionsKeepDuplicatesAndLeaveTheSourceAlone()
    {
        var random = new Random(158);
        for (int size = 0; size < 24; size++)
        for (int split = 0; split <= size; split++)
        {
            var ids = Enumerable.Range(0, size)
                .Select(_ => new Guid(random.Next(1, 12), 0, 0, new byte[8])).ToArray();
            Check(ids);
            Check(ids.Take(split).Order().Concat(ids.Skip(split).Order()).ToArray());
        }

        static void Check(Guid[] ids)
        {
            var before = ids.ToArray();
            Assert.Equal(before.Order(), NativeFieldOrder.ByIdentity(ids, static id => id));
            Assert.Equal(before, ids);
        }
    }

    [Fact]
    public void FieldSharingIsIndependentAndPreservesEveryRawReading()
    {
        var grid = new FireGrid(4, 1, 3);
        // Native tile order visits the taller second column before the lower third one.
        var soil = new List<TimberbornSurfaceSoilSample>
        {
            new(4, 0, 0, false, false), new(9, 1, 0, true, false),
            new(6, .5f, .1f, true, true), new(7, 0, 0, false, false)
        };
        var water = new List<TimberbornWaterColumnSample>
        {
            new(0, 0, 1, 3, .25f, 0, 0), new(2, 0, 1, 3, 1, .1f, 0)
        };
        var first = new TimberbornInitialEnvironmentCapture(grid, [0, 1, 2, 3, 5], soil, water);
        var same = first.RefreshFields(soil, water);
        Assert.NotSame(first, same);
        Assert.Same(first.SoilSurfaces, same.SoilSurfaces);
        Assert.Same(first.WaterColumns, same.WaterColumns);

        soil[2] = soil[2] with { Moisture = .6f };
        var moister = same.RefreshFields(soil, water);
        Assert.NotSame(same.SoilSurfaces, moister.SoilSurfaces);
        Assert.Same(same.WaterColumns, moister.WaterColumns);
        Assert.Equal(.5f, same.SoilSurfaces[1].Moisture);
        Assert.Equal(.6f, moister.SoilSurfaces[1].Moisture);
        Assert.Equal(soil.OrderBy(s => s.CellIndex), moister.SoilSurfaces);

        water[1] = water[1] with { Overflow = float.Epsilon };
        var overflowing = moister.RefreshFields(soil, water);
        Assert.Same(moister.SoilSurfaces, overflowing.SoilSurfaces);
        Assert.NotSame(moister.WaterColumns, overflowing.WaterColumns);
        Assert.Equal(0f, moister.WaterColumns[1].Overflow);
        Assert.Equal(float.Epsilon, overflowing.WaterColumns[1].Overflow);
        water[0] = water[0] with { Contamination = -0f };
        var signed = overflowing.RefreshFields(soil, water);
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(signed.WaterColumns[0].Contamination));
        Assert.Equal(0, BitConverter.SingleToInt32Bits(overflowing.WaterColumns[0].Contamination));
        water[1] = water[1] with { Depth = float.NaN };
        Assert.Throws<ArgumentException>(() => signed.RefreshFields(soil, water));
        soil[2] = soil[2] with { IsMoist = false };
        Assert.Throws<ArgumentException>(() => signed.RefreshFields(soil, []));
        Assert.True(same.SameReadings(first));
    }

    [Theory]
    [InlineData(33)]
    [InlineData(4096)]
    public void DenseAndSparseTerrainKeepExactSurfaceSupportAcrossWordBoundaries(int width)
    {
        var grid = new FireGrid(width, 1, 2);
        int[] cells = [32, 1, 31];
        TimberbornSurfaceSoilSample Soil(int x) => new(width + x, 0, 0, false, false);
        var capture = new TimberbornInitialEnvironmentCapture(grid, cells, [Soil(31), Soil(32)], []);
        cells[0] = 0;
        Assert.Equal(new[] { 1, 31, 32 }, capture.SolidVoxelIndices);
        Assert.Throws<ArgumentException>(() => capture.RefreshFields([Soil(0)], []));
        Assert.Throws<ArgumentException>(() => new TimberbornInitialEnvironmentCapture(grid, [32, 1, 32], [], []));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TimberbornInitialEnvironmentCapture(grid, [grid.CellCount], [], []));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(23)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(65)]
    public void NativeColumnsPreserveEveryLayerIncludingWordBoundaries(int depth)
    {
        var grid = new FireGrid(7, 3, depth);
        var expected = new List<int>();
        var words = new List<uint>();
        for (int tile = 0; tile < 21; tile++)
        {
            var column = new uint[(depth + 31) / 32];
            for (int z = 0; z < depth; z++)
            {
                if (tile == 0 || tile != 1 && (z + tile) % 3 == 0) continue;
                expected.Add(grid.ToIndex(tile % 7, tile / 7, z));
                column[z / 32] |= 1u << (z % 32);
            }
            words.AddRange(column);
        }
        Assert.Equal(expected.Order(), TerrainColumnBits.Expand(grid, words));
        var solid = expected.ToHashSet();
        for (int tile = 0; tile < 21; tile++)
        for (int ceiling = 0; ceiling <= depth; ceiling++)
        {
            int cell = tile + ceiling * 21;
            Assert.Equal(solid.Contains(cell - 21) && !solid.Contains(cell),
                TerrainColumnBits.IsSurface(grid, words, tile % 7, tile / 7, ceiling));
        }
        words.RemoveAt(words.Count - 1);
        Assert.Throws<ArgumentException>(() => TerrainColumnBits.Expand(grid, words).ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SoilAndWaterMatchCanonicalOrderingAndKeepInputIndependent(bool shuffled)
    {
        var grid = new FireGrid(8, 5, 7);
        var rows = new List<TimberbornSurfaceSoilSample>();
        var water = new List<TimberbornWaterColumnSample>();
        var solids = new List<int>();
        for (int y = 0; y < grid.Height; y++)
        for (int x = 0; x < grid.Width; x++)
        for (int z = 1 + (x+y) % 2; z < grid.Depth; z += 3)
        {
            int cell = grid.ToIndex(x, y, z);
            solids.Add(grid.ToIndex(x, y, z - 1));
            rows.Add(new(cell, cell, 0, true, false));
            water.Add(new(x, y, z, z + 1, .2f, .5f, 0));
        }
        if (shuffled)
        {
            rows.Reverse();
            water.Reverse();
        }
        var expectedSoil = rows.OrderBy(r => r.CellIndex).ToArray();
        var expectedWater = water.OrderBy(c => c.Y).ThenBy(c => c.X).ThenBy(c => c.Floor).ToArray();
        var original = new TimberbornInitialEnvironmentCapture(grid, solids, rows, water);
        var refreshed = original.RefreshFields(rows, water);
        rows[0] = default;
        water[0] = default;
        Assert.Equal(expectedSoil, refreshed.SoilSurfaces);
        Assert.Equal(expectedWater, refreshed.WaterColumns);
        Assert.True(original.SameReadings(refreshed));
        Assert.True(original.SameMaterialBaseline(refreshed));
    }

    [Fact]
    public void RefreshedSoilRejectsOverlapsAndInvalidIndicesEvenWhenGroupingByHeight()
    {
        var grid = new FireGrid(4, 1, 2);
        var capture = new TimberbornInitialEnvironmentCapture(grid, [0, 1, 2, 3], [], []);
        var soil = new List<TimberbornSurfaceSoilSample> { new(4, 0, 0, false, false), new(4, 1, 0, true, false) };
        Assert.Throws<ArgumentException>(() => capture.RefreshFields(soil, []));
        foreach (int outside in new[] { -1, grid.CellCount })
        {
            soil[1] = soil[1] with { CellIndex = outside };
            Assert.Throws<ArgumentOutOfRangeException>(() => capture.RefreshFields(soil, []));
        }
    }
}
