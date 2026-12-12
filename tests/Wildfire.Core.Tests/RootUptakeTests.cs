namespace Wildfire.Core.Tests;

public class RootUptakeTests
{
    [Fact]
    public void OnlyTheIrrigatedPineHoldsItsInitialMoistureAndSupplyCanChange()
    {
        var grove=new GroveFuel();
        var state=TreeFuel.InitialPine(.75,false);
        grove.Restore(1,1,state);
        grove.Restore(2,1,state);
        var roots=new RootSupply[GroveFuel.Count];
        var water=new double[GroveFuel.Count];
        var heat=new float[GroveFuel.Count];
        var first=grove[17]!;
        var second=grove[18]!;
        roots[17]=RootSupply.Full;
        for (int i=0;i<2400;i++) grove.Step(water,heat,moistRoots:roots);
        Assert.Equal(state.Moisture,first.Moisture);
        double dry=second.Moisture;
        Assert.InRange(dry,.13,.14);
        roots[17]=default;
        roots[18]=RootSupply.Full;
        for (int i=0;i<2400;i++) grove.Step(water,heat,moistRoots:roots);
        Assert.Equal(dry,first.Moisture);
        Assert.InRange(second.Moisture,.35,.36);
        Assert.Equal(0,first.Spent+second.Spent);
    }

    [Fact]
    public void RootsDoNotActAsStandingWaterOrRestoreBurnedFuel()
    {
        var tree=new TreeFuel(TreeFuel.InitialPine(1,false));
        tree.Step(0,1,roots:RootSupply.Full);
        Assert.Equal(.6,tree.Rate,12);
        Assert.Equal(1+TreeFuel.StepSeconds*(1.4*.6-.75-.3*.4),tree.Heat,12);
        for (int i=0;i<1600;i++) tree.Step(0,roots:RootSupply.Full);
        Assert.Equal(PineDamage.Exhausted,tree.Damage);
        Assert.True(tree.Moisture<.4);
        var exhausted=new TreeFuel(tree.Capture());
        for (int i=0;i<100;i++)
        {
            tree.Step(0,roots:RootSupply.Full);
            exhausted.Step(0);
        }
        Assert.Equal(exhausted.Capture(),tree.Capture());
    }

    [Fact]
    public void FloodContactAndRootsDoNotStack()
    {
        var state=new TreeFuelState(5,1,.2,0);
        var flooded=new TreeFuel(state);
        var rooted=new TreeFuel(state);
        for (int i=0;i<200;i++)
        {
            flooded.Step(.5);
            rooted.Step(.5,roots:RootSupply.Full);
        }
        Assert.Equal(flooded.Capture(),rooted.Capture());
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-.1f)]
    [InlineData(1.01f)]
    public void RejectInvalidSupply(float fraction)
    {
        Assert.Throws<ArgumentOutOfRangeException>(()=>new RootSupply(fraction));
    }

    [Fact]
    public void HalfSupplyConvergesToItsOwnEquilibriumAndResumesExactly()
    {
        // Uptake .006 * (1 - m) balances air drying .018 * m at m=.25.
        var tree=new TreeFuel(TreeFuel.InitialPine(.8,false));
        var half=new RootSupply(.5f);
        for (int i=0;i<20000;i++) tree.Step(0,roots:half);
        Assert.InRange(tree.Moisture,.25,.250001);
        var resumed=new TreeFuel(tree.Capture());
        for (int i=0;i<400;i++)
        {
            tree.Step(0,i==0 ? 1 : 0,half);
            resumed.Step(0,i==0 ? 1 : 0,half);
        }
        Assert.True(tree.Spent>0);
        Assert.Equal(tree.Capture(),resumed.Capture());
    }

    [Fact]
    public void InvalidSupplyCountDoesNotStartTheSimulation()
    {
        var grove=new GroveFuel();
        Assert.Throws<ArgumentException>(()=>grove.Step(new double[GroveFuel.Count],
            new float[GroveFuel.Count],moistRoots:new RootSupply[GroveFuel.Count-1]));
        grove.Plant(1,1);
    }
}
