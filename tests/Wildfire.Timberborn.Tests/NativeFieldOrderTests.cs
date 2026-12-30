using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeFieldOrderTests
{
    [Fact]
    public void DeclarationLookupChecksIdentityEvenForEmptyRoles()
    {
        var a = new TimberbornBodyInventoryDeclarations(Guid.NewGuid(), []);
        var b = new TimberbornBodyInventoryDeclarations(Guid.NewGuid(), []);
        var evidence = new TimberbornInventoryDeclarationCapture([b, a]);
        Assert.Same(a.Declarations, evidence.Get(a.EntityId));
        Assert.Same(b.Declarations, evidence.Get(b.EntityId));
        Assert.Throws<ArgumentException>(() => evidence.Get(Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => new TimberbornInventoryDeclarationCapture([b, a, b]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(65)]
    public void PackedNativeTerrainMatchesIndependentSolidsAcrossEditsAndCavities(int depth)
    {
        var terrain = new FireGrid(7, 5, depth);
        var world = terrain with { Depth = depth + 1 };
        var domain = new TimberbornWorldDomain(world, terrain);
        var random = new Random(depth);
        var solid = new List<int>();
        var soil = new List<TimberbornSurfaceSoilSample>();
        var words = new List<uint>();
        for (int y = 0; y < terrain.Height; y++)
        for (int x = 0; x < terrain.Width; x++)
        {
            var column = new uint[(depth + 31) / 32];
            bool supported = false;
            for (int z = 0; z <= depth; z++)
            {
                bool filled = z < depth && random.Next(2) == 0;
                int cell = world.ToIndex(x, y, z);
                if (filled)
                {
                    solid.Add(cell);
                    column[z / 32] |= 1u << (z % 32);
                }
                else if (supported) soil.Add(new(cell, 0, 0, false, false));
                supported = filled;
            }
            words.AddRange(column);
        }
        var packed = TimberbornInitialEnvironmentCapture.FromColumns(domain, words, soil, []);
        var indexed = TimberbornInitialEnvironmentCapture.ForOwnedDomain(domain, solid, soil, []);
        var updated = soil.Select((row, i) => row with { Moisture = i + 1, IsMoist = true }).ToList();
        var wet = packed.RefreshFields(updated, []);
        Assert.Equal(updated.OrderBy(row => row.CellIndex), wet.SoilSurfaces);
        Assert.True(wet.SharesSoilGeometry(packed));
        words[0] ^= 1;
        var edited = TimberbornInitialEnvironmentCapture.FromColumns(domain, words, [], []);
        Assert.False(packed.SameMaterialBaseline(edited));
        words.Clear();
        Assert.True(TimberbornMaterialBaseline.FromEnvironment(packed).Codes.SequenceEqual(
            TimberbornMaterialBaseline.FromEnvironment(indexed).Codes));
        Assert.Equal(solid.Order(), packed.SolidVoxelIndices);
        Assert.True(indexed.SameReadings(packed));
        Assert.True(packed.SameMaterialBaseline(indexed));
    }

    [Fact]
    public void ColumnReaderRejectsInvalidLengthPaddingAndSoilWithoutSupport()
    {
        var domain = new TimberbornWorldDomain(new(1, 1, 34), new(1, 1, 33));
        Assert.Throws<ArgumentException>(() => TimberbornInitialEnvironmentCapture.FromColumns(domain, [1], [], []));
        Assert.Throws<ArgumentException>(() => TimberbornInitialEnvironmentCapture.FromColumns(domain, [1, 2], [], []));
        Assert.Throws<ArgumentException>(() => TimberbornInitialEnvironmentCapture.FromColumns(domain, [1, 0],
            [new(33, 0, 0, false, false)], []));
    }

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

    [Fact]
    public void FullNativeCaptureKeepsOnlyTheFinalSiteAndValueArrays()
    {
        var domain = new TimberbornWorldDomain(new(128, 128, 33), new(128, 128, 23));
        const int count = 128 * 128;
        var solid = new List<uint>();
        var soil = new List<TimberbornSurfaceSoilSample>();
        var water = new List<TimberbornWaterColumnSample>();
        for (int tile = 0; tile < count; tile++)
        {
            int z = 1 + tile % 5;
            solid.Add((1u << z) - 1);
            soil.Add(new(tile + z * count, .5f, 0, true, false));
            water.Add(new(tile % 128, tile / 128, z, 255, 1, 0, 0));
        }
        TimberbornInitialEnvironmentCapture.FromColumns(domain, solid, soil, water);
        long start = GC.GetAllocatedBytesForCurrentThread();
        var capture = TimberbornInitialEnvironmentCapture.FromColumns(domain, solid, soil, water);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        // One solid word, soil cell/slot/moisture and water x/y/floor/ceiling/depth.
        Assert.True(bytes < count * 9L * sizeof(int) + 32768, $"Full capture allocated {bytes} bytes");
        Assert.Equal(soil, capture.NativeSoilOrder);
        Assert.Equal(water, capture.WaterColumns);
    }

    [Fact]
    public void SinglePassInputsKeepOriginalSoilOrderAndCanonicalReadings()
    {
        var grid = new FireGrid(3, 1, 5);
        List<TimberbornSurfaceSoilSample> soil =
            [new(9, 3, 0, true, false), new(5, 2, 0, true, false), new(3, 1, 0, true, false)];
        List<TimberbornWaterColumnSample> water =
            [new(2, 0, 1, 5, .2f, 0, 0), new(0, 0, 3, 5, .3f, 0, 0), new(0, 0, 1, 2, .4f, 0, 0)];
        var capture = new TimberbornInitialEnvironmentCapture(grid, [0, 2, 6], Once(soil), Once(water));
        Assert.Equal(soil, capture.NativeSoilOrder);
        Assert.Equal(soil.OrderBy(row => row.CellIndex), capture.SoilSurfaces);
        Assert.Equal(water.OrderBy(row => row.X).ThenBy(row => row.Floor), capture.WaterColumns);

        static IEnumerable<T> Once<T>(List<T> rows)
        {
            var queue = new Queue<T>(rows);
            return Read();
            IEnumerable<T> Read()
            {
                Assert.NotEmpty(queue);
                while (queue.TryDequeue(out var item)) yield return item;
            }
        }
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
        var soilOrder = rows.ToArray();
        var waterOrder = water.ToArray();
        var expectedSoil = rows.OrderBy(r => r.CellIndex).ToArray();
        var expectedWater = water.OrderBy(c => c.Y).ThenBy(c => c.X).ThenBy(c => c.Floor).ToArray();
        var original = new TimberbornInitialEnvironmentCapture(grid, solids, rows, water);
        var refreshed = original.RefreshFields(rows, water);
        Assert.Equal(soilOrder, rows);
        Assert.Equal(waterOrder, water);
        rows[0] = default;
        water[0] = default;
        Assert.Equal(soilOrder, refreshed.NativeSoilOrder);
        Assert.Equal(expectedSoil, refreshed.SoilSurfaces);
        Assert.Equal(expectedWater, refreshed.WaterColumns);
        Assert.True(original.SameReadings(refreshed));
        Assert.True(original.SameMaterialBaseline(refreshed));
    }

    [Fact]
    public void StableSitesKeepFreshValuesAndDoNotRetainMutableInputs()
    {
        var grid = new FireGrid(3, 1, 4);
        List<TimberbornSurfaceSoilSample> soil = [new(6, 0, 0, false, false), new(4, 1, 0, true, false)];
        List<TimberbornWaterColumnSample> water = [new(0, 0, 2, 4, 0, 0, 0), new(1, 0, 1, 4, .2f, 0, 0)];
        var before = new TimberbornInitialEnvironmentCapture(grid, [3, 1, 2], soil, water);
        soil[0] = new(6, float.Epsilon, .3f, true, true);
        soil[1] = new(4, -0f, 0, false, false);
        water[0] = water[0] with { Depth = float.Epsilon, Contamination = .4f, Overflow = .1f };
        water[1] = water[1] with { Depth = -0f, Overflow = .5f };
        var after = before.RefreshFields(soil, water);
        Assert.True(after.SharesSoilGeometry(before));
        Assert.True(after.SharesWaterGeometry(before));
        Assert.True(after.SameMaterialBaseline(before));
        Assert.False(after.SameReadings(before));
        Assert.Equal(soil.AsEnumerable().Reverse(), after.SoilSurfaces);
        Assert.Equal(water, after.WaterColumns);
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(after.SoilSurfaces[0].Moisture));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(after.WaterColumns[1].Depth));
        soil.Clear();
        water.Clear();
        Assert.Equal(.3f, after.SoilSurfaces[1].Contamination);
        Assert.Equal(0f, before.SoilSurfaces[1].Contamination);
        Assert.Equal(.5f, after.WaterColumns[1].Overflow);
        Assert.Equal(0f, before.WaterColumns[1].Overflow);
        Assert.Single(after.ReadContacts());
        Assert.NotEqual(before.ReadContacts().Single(), after.ReadContacts().Single());
    }

    [Fact]
    public void SameLengthEditsRevalidateSitesIndependentlyAndRebuildNativeOrder()
    {
        var grid = new FireGrid(3, 1, 4);
        List<TimberbornSurfaceSoilSample> soil = [new(6, 0, 0, false, false), new(4, 1, 0, true, false)];
        List<TimberbornWaterColumnSample> water = [new(0, 0, 0, 2, 0, 0, 0), new(0, 0, 2, 4, 1, 0, 0)];
        var first = new TimberbornInitialEnvironmentCapture(grid, [3, 1, 2], soil, water);
        soil.Reverse();
        var reordered = first.RefreshFields(soil, water);
        Assert.True(first.SameReadings(reordered));
        Assert.True(first.SharesWaterGeometry(reordered));
        soil[1] = soil[1] with { CellIndex = 5 };
        var moved = reordered.RefreshFields(soil, water);
        Assert.False(moved.SharesSoilGeometry(reordered));
        Assert.False(moved.SameMaterialBaseline(reordered));
        water[1] = water[1] with { Ceiling = 3 };
        var lowered = moved.RefreshFields(soil, water);
        Assert.True(lowered.SharesSoilGeometry(moved));
        Assert.False(lowered.SharesWaterGeometry(moved));
        Assert.Equal(water, lowered.WaterColumns);
        water[1] = water[1] with { Floor = 1 };
        Assert.Throws<ArgumentException>(() => lowered.RefreshFields(soil, water));
        water[1] = water[1] with { X = 2 };
        Assert.Equal(water, lowered.RefreshFields(soil, water).WaterColumns);
        soil[1] = soil[0];
        Assert.Throws<ArgumentException>(() => lowered.RefreshFields(soil, water));
    }

    [Fact]
    public void MatchingCoordinatesCannotBypassValidationOfAnyReading()
    {
        var grid = new FireGrid(1, 1, 2);
        List<TimberbornSurfaceSoilSample> soil = [new(1, 0, 0, false, false)];
        List<TimberbornWaterColumnSample> water = [new(0, 0, 1, 2, 0, 0, 0)];
        var first = new TimberbornInitialEnvironmentCapture(grid, [0], soil, water);
        var row = soil[0];
        foreach (var invalid in new[] { row with { Moisture = float.NaN }, row with { IsMoist = true },
            row with { Contamination = -1 }, row with { IsContaminated = true } })
        {
            soil[0] = invalid;
            Assert.Throws<ArgumentException>(() => first.RefreshFields(soil, water));
        }
        soil[0] = row;
        var column = water[0];
        foreach (var invalid in new[] { column with { Depth = -1 }, column with { Overflow = float.PositiveInfinity },
            column with { Contamination = float.NaN } })
        {
            water[0] = invalid;
            Assert.Throws<ArgumentException>(() => first.RefreshFields(soil, water));
        }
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
