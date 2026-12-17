using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BrigadePanelTests
{
    [Fact]
    public void FireClosureTakesPrecedenceOverThePausedWorkplace()
    {
        Assert.Equal("Wildfire.FireBell.Hot", BrigadePanel.Closure(true, false, true, true));
        Assert.Equal("Wildfire.FireBell.Damaged", BrigadePanel.Closure(true, true, false, true));
        Assert.Equal("Wildfire.FireBell.Paused", BrigadePanel.Closure(true, false, false, false));
        Assert.Equal("Wildfire.FireBell.Construction", BrigadePanel.Closure(false, false, true, false));
        Assert.Null(BrigadePanel.Closure(true, true, false, false));
    }

    [Fact]
    public void KeeperChangesDoNotWaitForTheNextDispatchSurvey()
    {
        var vacant = BellStandby.NoKeeper;
        var arriving = BellStandby.AwaitingKeeper;
        Assert.Equal(vacant, BrigadePanel.CurrentStandby(arriving, vacant, true));
        Assert.Equal(arriving, BrigadePanel.CurrentStandby(vacant, arriving, true));
        Assert.Equal(BellStandby.Rechecking, BrigadePanel.CurrentStandby(arriving, null, true));
        Assert.Equal(BellStandby.Disconnected, BrigadePanel.CurrentStandby(arriving, vacant, false));
        Assert.Equal(BellStandby.OffDuty, BrigadePanel.CurrentStandby(BellStandby.Watching, BellStandby.OffDuty, true));
        Assert.Equal(BellStandby.NoShore, BrigadePanel.CurrentStandby(BellStandby.NoShore, null, true));
        Assert.Equal(BellStandby.Error, BrigadePanel.CurrentStandby(BellStandby.Error, vacant, true));
    }

    [Theory]
    [InlineData(BorrowedDutyPhase.FetchingWater, false, "Fetch")]
    [InlineData(BorrowedDutyPhase.AwaitingCredit, false, "Fetch")]
    [InlineData(BorrowedDutyPhase.ApproachingFire, true, "Deliver")]
    [InlineData(BorrowedDutyPhase.AwaitingApplication, true, "Deliver")]
    [InlineData(BorrowedDutyPhase.Returning, true, "ReturnWater")]
    [InlineData(BorrowedDutyPhase.Returning, false, "Return")]
    [InlineData(BorrowedDutyPhase.Idle, false, null)]
    [InlineData(BorrowedDutyPhase.ApproachingFire, false, null)]
    public void OnlyReportWaterActuallyInEquipment(BorrowedDutyPhase phase, bool full, string? state)
    {
        Assert.Equal(state is null ? null : "Wildfire.Brigade." + state, BrigadePanel.BucketMessage(phase, full));
    }
}
