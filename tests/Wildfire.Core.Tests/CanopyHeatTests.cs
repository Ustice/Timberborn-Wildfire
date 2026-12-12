namespace Wildfire.Core.Tests;

public sealed class CanopyHeatTests
{
    [Fact]
    public void ExchangeIsBounded()
    {
        Assert.InRange(CanopyHeat.Uptake, 0f, 1f);
        Assert.Equal(.03, CanopyHeat.Uptake*2, 6);
    }

    [Fact]
    public void NeighborBurnsBeforeDiagonalAndWaterProtects()
    {
        var grove = new GroveFuel();
        int tile = 3*GroveFuel.Width+3;
        grove.Plant(3,3);
        grove.Plant(4,3);
        grove.Plant(2,3);
        grove.Plant(4,4);
        var water = new double[GroveFuel.Count];
        var dose = new float[GroveFuel.Count];
        water[tile-1] = .246;
        for (int t=0; t<120; t++)
            grove.Step(water,dose,t==0 ? tile : -1);
        Assert.True(grove[tile+1]!.Remaining < TreeFuel.Capacity);
        Assert.Equal(TreeFuel.Capacity,grove[tile+GroveFuel.Width+1]!.Remaining);
        Assert.Equal(TreeFuel.Capacity,grove[tile-1]!.Remaining);
    }

    [Fact]
    public void RadiationUsesThePriorStepInBothDirections()
    {
        var grove = new GroveFuel();
        int tile = 3*GroveFuel.Width+3;
        for (int x=2;x<=4;x++) grove.Plant(x,3);
        var water = new double[GroveFuel.Count];
        var dose = new float[GroveFuel.Count];
        grove.Step(water,dose,tile);
        Assert.Equal(0,grove[tile+1]!.Heat);
        grove.Step(water,dose);
        Assert.True(grove[tile+1]!.Heat > 0);
        Assert.Equal(grove[tile-1]!.Heat,grove[tile+1]!.Heat);
        Assert.Throws<ArgumentOutOfRangeException>(()=>grove.Plant(0,3));
        Assert.Throws<InvalidOperationException>(()=>grove.Plant(2,3));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(20, false)]
    public void DrainedStripCanIgniteWhileNeighborsStillBurn(int seconds, bool spreads)
    {
        var grove = new GroveFuel();
        for (int x=2;x<=4;x++) grove.Plant(x,3);
        int middle = 3*GroveFuel.Width+3;
        var water = new double[GroveFuel.Count];
        var dose = new float[GroveFuel.Count];
        water[middle] = 1;
        grove.Step(water,dose,middle-1);
        grove.Step(water,dose,middle+1);
        for (int t=2;t<seconds/TreeFuel.StepSeconds;t++) grove.Step(water,dose);
        var protectedTree = grove[middle]!;
        Assert.Equal(TreeFuel.Capacity,protectedTree.Remaining);
        Assert.Equal(0,protectedTree.Rate);

        water[middle] = 0;
        for (int t=0;t<10/TreeFuel.StepSeconds;t++) grove.Step(water,dose);
        Assert.Equal(spreads,protectedTree.Remaining < TreeFuel.Capacity);
    }
}
