using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class PackedCellTests
{
    [Fact]
    public void PackRoundTripsFields()
    {
        ushort cell = PackedCell.Pack(15, 14, 3, 2, 1, 7);

        Assert.Equal(15, PackedCell.Fuel(cell));
        Assert.Equal(14, PackedCell.Heat(cell));
        Assert.Equal(3, PackedCell.Flammability(cell));
        Assert.Equal(2, PackedCell.Water(cell));
        Assert.Equal(1, PackedCell.Terrain(cell));
        Assert.Equal(7, PackedCell.BurningLevel(cell));
    }

    [Fact]
    public void BurningFuelSearchMatchesTheIndividualFieldsForEveryPackedWord()
    {
        var words = Enumerable.Range(0, 65536).Select(i => (ushort)i).ToArray();
        var expected = Enumerable.Range(0, words.Length)
            .Where(i => PackedCell.BurningLevel(words[i]) > 0 && PackedCell.Fuel(words[i]) > 0);
        Assert.Equal(expected, FindAll(words));
        Assert.Equal(expected, FindAll(Array.AsReadOnly(words)));
    }

    [Fact]
    public void BurningFuelSearchSkipsSpentFlamesWithoutBorrowingFuelAcrossWords()
    {
        ushort[] words = [0x2000, 0x1fff, 0xe000, 0xf, 0, 0, 0, 0, 0x2001, 0xe002, 0x2000, 0x800f];
        for (int size = 0; size <= words.Length; size++)
            Assert.Equal(new[] { 8, 9, 11 }.Where(i => i < size), FindAll(words[..size]));
        Assert.Equal(9, PackedCell.FindBurningFuel(words, 9));
        Assert.Equal(-1, PackedCell.FindBurningFuel(words, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => PackedCell.FindBurningFuel(words, -1));
    }

    private static IEnumerable<int> FindAll(IReadOnlyList<ushort> cells)
    {
        for (int start = 0; ; )
        {
            int next = PackedCell.FindBurningFuel(cells, start);
            if (next < 0) yield break;
            Assert.InRange(next, start, cells.Count - 1);
            yield return next;
            start = next + 1;
        }
    }

    [Fact]
    public void SettersOnlyChangeTargetFields()
    {
        ushort cell = PackedCell.Pack(1, 2, 3, 1, 1, 4);

        cell = PackedCell.SetFuel(cell, 9);
        cell = PackedCell.SetHeat(cell, 10);
        cell = PackedCell.SetWater(cell, 2);

        Assert.Equal(9, PackedCell.Fuel(cell));
        Assert.Equal(10, PackedCell.Heat(cell));
        Assert.Equal(3, PackedCell.Flammability(cell));
        Assert.Equal(2, PackedCell.Water(cell));
        Assert.Equal(1, PackedCell.Terrain(cell));
        Assert.Equal(4, PackedCell.BurningLevel(cell));
    }

    [Fact]
    public void BurningLevelSetterOnlyChangesBurningLevel()
    {
        ushort cell = PackedCell.Pack(5, 10, 3, 1, 1, 0);
        ushort changed = PackedCell.SetBurningLevel(cell, 6);

        Assert.Equal(5, PackedCell.Fuel(changed));
        Assert.Equal(10, PackedCell.Heat(changed));
        Assert.Equal(3, PackedCell.Flammability(changed));
        Assert.Equal(1, PackedCell.Water(changed));
        Assert.Equal(1, PackedCell.Terrain(changed));
        Assert.Equal(6, PackedCell.BurningLevel(changed));
    }
}
