namespace Wildfire.Core.Tests;

public class PineScarTests
{
    [Fact]
    public void OnlyNewGrowthAddsFuelBetweenIncidents()
    {
        var scar = new PineScar(7, 3);
        var tree = new TreeFuel(scar.Reapply(.75, false));
        Assert.Equal(10.5, tree.Initial);
        Assert.Equal(6.5, tree.Remaining);
        Assert.Equal(4, tree.Spent);
        Assert.Equal(PineDamage.Scorched, tree.Damage);
        var again = new PineScar(tree.Initial, tree.Remaining);
        Assert.Equal(tree.Capture(), again.Reapply(.75, false));
        Assert.Equal(3, scar.Reapply(.5, false).Remaining);
    }

    [Fact]
    public void NativeDeathDoesNotReplaceLostFuel()
    {
        var exhausted = new PineScar(2, 0);
        var tree = new TreeFuel(exhausted.Reapply(1, true));
        Assert.Equal(PineDamage.Exhausted, tree.Damage);
        Assert.Equal(2, tree.Spent);
        Assert.Equal(0, tree.Moisture);
        Assert.Equal(0, exhausted.Reapply(1, false).Remaining);
        Assert.Equal(1, new PineScar(2, 1).Reapply(1, true).Remaining);
    }

    [Theory]
    [InlineData(1,1)]
    [InlineData(0,0)]
    [InlineData(14,-1)]
    [InlineData(15,1)]
    [InlineData(double.NaN,0)]
    [InlineData(2,double.NaN)]
    public void RejectNonDamage(double initial, double remaining)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PineScar(initial,remaining));
    }
}
