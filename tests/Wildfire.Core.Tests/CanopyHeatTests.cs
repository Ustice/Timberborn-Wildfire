namespace Wildfire.Core.Tests;

public sealed class CanopyHeatTests
{
    [Fact]
    public void CoolerAirCannotWarmFuel()
    {
        Assert.Equal(0, CanopyHeat.Incoming(1, .7, 0, 0));
        Assert.True(CanopyHeat.Incoming(.7, 1, 0, 0) > 0);
    }

    [Fact]
    public void NeighborBurnsBeforeDiagonalAndWaterProtects()
    {
        var side = new TreeFuel();
        var corner = new TreeFuel();
        var wet = new TreeFuel();
        for (int i=0; i<400; i++)
        {
            side.Step(0, CanopyHeat.Incoming(side.Heat, 0, 1, 0));
            corner.Step(0, CanopyHeat.Incoming(corner.Heat, 0, 0, 1));
            wet.Step(.246, CanopyHeat.Incoming(wet.Heat, 0, 1, 0));
        }
        Assert.True(side.Remaining < TreeFuel.Capacity);
        Assert.Equal(TreeFuel.Capacity, corner.Remaining);
        Assert.Equal(TreeFuel.Capacity, wet.Remaining);
    }
}
