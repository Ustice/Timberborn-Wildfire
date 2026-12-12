namespace Wildfire.Core.Tests;

public class PineInputTests
{
    [Fact]
    public void SaplingHasLessFuelWithoutPreexistingDamage()
    {
        var pine = new TreeFuel(TreeFuel.InitialPine(.25, true));
        Assert.Equal(3.5, pine.Remaining);
        Assert.Equal(0, pine.Spent);
        pine.Step(0, 1);
        var restored = new TreeFuel(pine.Capture());
        Assert.Equal(pine.Spent, restored.Spent);
        for (int i=0; i<200; i++) restored.Step(0);
        Assert.Equal(3.5, restored.Spent);
        Assert.Equal(0, restored.Remaining);
    }

    [Fact]
    public void LivingPinesResistInitialBurnWithTheSameFuel()
    {
        var live = new TreeFuel(TreeFuel.InitialPine(1, false));
        var dead = new TreeFuel(TreeFuel.InitialPine(1, true));
        Assert.Equal(live.Remaining, dead.Remaining);
        live.Step(0, 1);
        dead.Step(0, 1);
        Assert.True(live.Spent < dead.Spent);
        Assert.Equal(new TreeFuel().Initial, dead.Initial);
    }

    [Fact]
    public void RejectInconsistentFuel()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TreeFuel.InitialPine(double.NaN, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TreeFuelState(5,0,0,0,4));
    }
}
