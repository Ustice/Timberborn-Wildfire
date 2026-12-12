using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BrigadeActivityTests
{
    [Theory]
    [InlineData(BorrowedDutyPhase.FetchingWater, "Fetching")]
    [InlineData(BorrowedDutyPhase.AwaitingCredit, "Fetching")]
    [InlineData(BorrowedDutyPhase.ApproachingFire, "Delivering")]
    [InlineData(BorrowedDutyPhase.AwaitingApplication, "Delivering")]
    [InlineData(BorrowedDutyPhase.Returning, "Returning")]
    [InlineData(BorrowedDutyPhase.Idle, "Watching")]
    public void PanelFollowsWorkerEvenWhenTheTargetDisappears(BorrowedDutyPhase phase, string expected)
    {
        var activity = new BrigadeActivity().Include(phase);
        Assert.Equal("Wildfire.FireBell." + expected, activity.Message(BellStandby.Watching, 0));
    }

    [Fact]
    public void CountAcceptedJobsSeparatelyFromOffers()
    {
        var activity = new BrigadeActivity();
        Assert.Equal("Wildfire.FireBell.Calling", activity.Message(BellStandby.NoVolunteer, 1));
        Assert.Equal("Wildfire.FireBell.NoKeeper", activity.Message(BellStandby.NoKeeper, 1));
        activity = activity.Include(BorrowedDutyPhase.ApproachingFire).Include(BorrowedDutyPhase.Returning);
        Assert.Equal(new BrigadeActivity(0, 1, 1), activity);
        Assert.Equal("Wildfire.FireBell.Crew", activity.Message(BellStandby.NoStorage, 1));
        Assert.Equal("Wildfire.FireBell.Error", activity.Message(BellStandby.Error, 1));
    }
}
