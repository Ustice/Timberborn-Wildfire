namespace Wildfire.Core.Tests;

public sealed class OilFlareTests
{
    [Fact]
    public void AShortUpwardPulseOnlyAddsHeatAndDoesNotWrapOrPunchDown()
    {
        var grid = new FireGrid(4, 3, 3);
        int cell = grid.ToIndex(0, 2, 1);
        var changes = new OilFlare(cell, 1).Heat(grid).ToDictionary(c => c.CellIndex);
        Assert.Equal(4, changes.Count);
        Assert.Equal(new FireSimChange(cell, AddHeat: 2), changes[cell]);
        foreach (int offset in new[] { 12, 1, -4 })
            Assert.Equal(new FireSimChange(cell + offset, AddHeat: 1), changes[cell + offset]);
        var top = grid.ToIndex(1, 1, 2);
        Assert.Equal(5, new OilFlare(top, 1).Heat(grid).Count());
    }

    [Fact]
    public void LargerLossHeatsMoreButIsBounded()
    {
        var grid = new FireGrid(3, 3, 2);
        Assert.Empty(new OilFlare(4, 0).Heat(grid));
        var small = new OilFlare(4, 1).Heat(grid).ToDictionary(c => c.CellIndex);
        var large = new OilFlare(4, 2).Heat(grid).ToArray();
        Assert.Equal(6, large.Length);
        foreach (var c in large)
        {
            int rise = c.CellIndex is 4 or 13 ? 1 : 0;
            Assert.Equal(small[c.CellIndex].AddHeat + rise, c.AddHeat);
        }
        Assert.Equal(large, new OilFlare(4, int.MaxValue).Heat(grid));
    }
}
