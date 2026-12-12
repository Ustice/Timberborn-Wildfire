namespace Wildfire.Core.Tests;

public class SalvageDelayTests
{
    private static GroveFuel Stand(double remaining=14, double heat=0, double rate=0)
    {
        var fuel=new GroveFuel();
        fuel.Restore(1,1,new TreeFuelState(remaining,heat,0,rate));
        return fuel;
    }

    [Fact]
    public void WaitsTwentyFullExchangesAfterLossEvenIfLastStepIsQuiet()
    {
        var wait=new SalvageDelay();
        var ash=Stand(0);
        Assert.False(wait.Observe(4,ash));
        for (int tick=8;tick<=80;tick+=4) Assert.False(wait.Observe(tick,ash));
        Assert.True(wait.Observe(84,ash));
    }

    [Fact]
    public void HotTrunksAndFlickersRestartTheWait()
    {
        var wait=new SalvageDelay();
        var ash=Stand(0);
        for (int tick=4;tick<=80;tick+=4) Assert.False(wait.Observe(tick,ash));
        Assert.False(wait.Observe(84,Stand(0,TreeFuel.IgnitionHeat)));
        for (int tick=88;tick<=160;tick+=4) Assert.False(wait.Observe(tick,ash));
        Assert.False(wait.Observe(164,Stand(0,0,.001)));
        for (int tick=168;tick<=240;tick+=4) Assert.False(wait.Observe(tick,ash));
        Assert.True(wait.Observe(244,ash));
    }

    [Fact]
    public void ColdStartCannotClearAFutureFire()
    {
        var wait=new SalvageDelay();
        for (int tick=4;tick<=120;tick+=4) Assert.False(wait.Observe(tick,Stand()));
        Assert.Throws<ArgumentException>(()=>wait.Observe(128,Stand()));
    }
}
