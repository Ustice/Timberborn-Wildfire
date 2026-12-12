namespace Wildfire.Core.Tests;

public class GroveCoolingTests
{
    private readonly float[] dose = new float[GroveFuel.Count];
    private readonly GroveCooling cooling = new();

    private static GroveFuel Stand(double remaining=14, double heat=0, double rate=0)
    {
        var fuel = new GroveFuel();
        fuel.Restore(1,1,new TreeFuelState(remaining,heat,0,rate));
        return fuel;
    }

    [Fact]
    public void EmptyAirIsColdButPendingDoseCanIgnite()
    {
        var fuel = Stand(heat:.25);
        dose[17] = .06f;
        Assert.False(cooling.CanEnd(4,fuel,dose));
        Assert.Equal(0,cooling.AirHeatLimit);
        dose[17] = 0;
        Assert.True(cooling.CanEnd(8,fuel,dose));
    }

    [Fact]
    public void FinalFlameKeepsIncidentAlive()
    {
        Assert.False(cooling.CanEnd(4,Stand(13.99,0,.4),dose));
    }

    [Fact]
    public void ExhaustedTreeCanLeaveEnoughHeatForAnotherTree()
    {
        var fuel = Stand(0);
        fuel.Plant(2,1);
        Assert.False(cooling.CanEnd(4,fuel,dose));
        Assert.True(cooling.AirHeatLimit > 42);
        for (int tick=8; tick<1200; tick+=4) cooling.CanEnd(tick,fuel,dose);
        Assert.True(cooling.CanEnd(1200,fuel,dose));
    }

    [Fact]
    public void RefuseSkippedObservationsOrCorruptInputs()
    {
        Assert.Throws<ArgumentException>(()=>cooling.CanEnd(8,Stand(),dose));
        dose[17] = float.NaN;
        Assert.Throws<ArgumentOutOfRangeException>(()=>cooling.CanEnd(4,Stand(),dose));
        dose[17] = 0;
        cooling.CanEnd(4,Stand(10),dose);
        Assert.Throws<InvalidOperationException>(()=>cooling.CanEnd(8,Stand(),dose));
    }
}
