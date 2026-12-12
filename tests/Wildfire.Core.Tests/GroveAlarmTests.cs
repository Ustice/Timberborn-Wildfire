namespace Wildfire.Core.Tests;

public class GroveAlarmTests
{
    private static GroveFuel Burning(params int[] tiles)
    {
        var grove = new GroveFuel(new GroveExtent(32, 16), new byte[512]);
        foreach (int tile in tiles)
            grove.Restore(tile % 32, tile / 32, new TreeFuelState(1, 1, 0, .5));
        return grove;
    }

    [Fact]
    public void ANewFlameAfterQuietGetsItsOwnAlarm()
    {
        var alarm = new GroveAlarm();
        Assert.Null(alarm.Observe(Burning()));
        Assert.Equal(110, alarm.Observe(Burning(110)));
        Assert.Null(alarm.Observe(Burning(110, 142)));
        Assert.Null(alarm.Observe(Burning(142)));
        Assert.Null(alarm.Observe(Burning()));
        Assert.Equal(262, alarm.Observe(Burning(262)));
    }

    [Fact]
    public void ALoadedResponseDoesNotRingAgainUntilTheGroveIsQuiet()
    {
        var alarm = new GroveAlarm(alreadyResponding: true);
        Assert.Null(alarm.Observe(Burning(265)));
        Assert.Null(alarm.Observe(Burning()));
        Assert.Equal(110, alarm.Observe(Burning(142, 110)));
        Assert.Null(alarm.Observe(Burning(110)));
    }

    [Fact]
    public void HeatWithoutCombustionDoesNotDispatch()
    {
        var grove = new GroveFuel();
        grove.Restore(2, 3, new TreeFuelState(1, 1, 0, 0));
        Assert.Null(new GroveAlarm().Observe(grove));
    }
}
