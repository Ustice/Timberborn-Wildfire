using Wildfire.Core;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Core.Tests;

public sealed class PlannedBurnWatchTests
{
    private static readonly PlannedBurn Covered = new([default], 0, 0, 0, 0, 0, 0, default, false);

    [Theory]
    [InlineData(0.5f, 1.01f, false)]
    [InlineData(0.5f, 1f, true)]
    [InlineData(0.5f, 0.01f, true)]
    [InlineData(0.5f, 0f, false)]
    [InlineData(1f, 0.5f, false)]
    [InlineData(0f, 0.5f, false)]
    public void OnlyTheFinalHourOfAFiniteShiftWarns(float fraction, float left, bool expected) =>
        Assert.Equal(expected, BurnWatch.EndingSoon(Covered, fraction, left));

    [Fact]
    public void WarnWhenAtLeastOneSiteHasAWatchEvenIfShortOfWaterOrVolunteers()
    {
        var unattended = Covered with
        {
            Sites = [default, default, default],
            OutsideResponseRange = 1, SitesWithoutDistrict = 1, InRangeWithoutStaff = 1
        };
        Assert.False(Ending(unattended));
        Assert.False(Ending(unattended with { InRangeWithoutStaff = 0, SitesOffDuty = 1 }));
        Assert.False(Ending(unattended with { InRangeWithoutStaff = 0, SitesAwaitingKeeper = 1 }));
        Assert.True(Ending(unattended with { InRangeWithoutStaff = 0, SitesWithWardenAway = 1 }));
        Assert.True(Ending(unattended with { InRangeWithoutStaff = 0, SitesWithoutWardenWater = 1 }));
        Assert.True(Ending(unattended with { InRangeWithoutStaff = 0, SitesWithoutBrigadeStaff = 1 }));

        static bool Ending(PlannedBurn plan) => BurnWatch.EndingSoon(plan, 0.5f, 0.25f);
    }
}
