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
        Assert.Equal(new FireSimChange(cell, AddHeat: 4), changes[cell]);
        foreach (var (offset, heat) in new[] { (12, 3), (1, 1), (-4, 1) })
            Assert.Equal(new FireSimChange(cell + offset, AddHeat: (byte)heat), changes[cell + offset]);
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
        Assert.All(large, c => Assert.True(c.AddHeat > small[c.CellIndex].AddHeat));
        Assert.Equal(large, new OilFlare(4, int.MaxValue).Heat(grid));
    }
}
