using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Tests;

public sealed class WardenReserveTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(5, 5)]
    [InlineData(20, 20)]
    [InlineData(int.MaxValue, 20)]
    public void TargetsStayWithinTheStationTank(int setting, int expected) =>
        Assert.Equal(expected, WardenReserve.Target(setting));

    [Theory]
    [InlineData(1, 0, 0, 1)]
    [InlineData(1, 1, 0, 0)]
    [InlineData(5, 1, 2, 2)]
    [InlineData(5, 2, 3, 0)]
    [InlineData(1, 3, 2, 0)]
    [InlineData(20, 17, 2, 1)]
    public void CarriersOnlyRequestTheShortfall(int target, int stored, int incoming, int expected) =>
        Assert.Equal(expected, WardenReserve.Missing(target, stored, incoming));

    [Fact]
    public void WatchDefersOnlyNonessentialTripsAndExpiresAcrossMidnight()
    {
        const float now = 215.98f;
        const float deadline = now + WardenReserve.WatchDays;
        Assert.True(WardenReserve.StayOnWatch(deadline, now, true));
        Assert.True(WardenReserve.StayOnWatch(deadline, now - 1f / 768f, true));
        Assert.True(WardenReserve.StayOnWatch(deadline, 216f, true));
        Assert.False(WardenReserve.StayOnWatch(deadline, 216f, false));
        Assert.False(WardenReserve.StayOnWatch(deadline, deadline, true));
        Assert.False(WardenReserve.StayOnWatch(0, now, true));
        Assert.False(WardenReserve.StayOnWatch(float.PositiveInfinity, now, true));
        Assert.False(WardenReserve.StayOnWatch(now + 1, now, true));
    }
}
