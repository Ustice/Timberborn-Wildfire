namespace Wildfire.Core.Tests;

public class TreeFuelTests
{
    [Fact]
    public void ContactReducesBurnThenQuenchesWithoutRecovery()
    {
        var tree = new TreeFuel();
        tree.Step(0, 1);
        for (int i=0;i<200;i++) tree.Step(0);
        Assert.Equal(1d, tree.Rate);
        for (int i=0;i<120;i++) tree.Step(.246);
        Assert.InRange(tree.Rate,.1,.9);
        for (int i=0;i<120;i++) tree.Step(1.29);
        Assert.Equal(0d,tree.Rate);
        double saved = tree.Remaining;
        double wet = tree.Moisture;
        for (int i=0;i<400;i++) tree.Step(0);
        Assert.Equal(saved,tree.Remaining);
        Assert.True(tree.Moisture < wet);
        Assert.True(saved > 0);
    }

    [Fact]
    public void DryFuelRunsOutAndCools()
    {
        var tree = new TreeFuel();
        tree.Step(0,1);
        for (int i=0;i<1200;i++) tree.Step(0);
        Assert.Equal(0d, tree.Remaining);
        Assert.InRange(tree.Heat,0,.001);
    }
}
