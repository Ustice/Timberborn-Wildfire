using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BrigadePanelTests
{
    [Fact]
    public void AnOptedInWorkplaceCanStillHaveNoCrewOnShift()
    {
        Assert.Equal(BellStandby.NoParticipation, default(BrigadeStaffing).Shortage);
        Assert.Equal(BellStandby.NoCrew, new BrigadeStaffing(3, 0).Shortage);
        Assert.Null(new BrigadeStaffing(3, 1).Shortage);
        Assert.Equal("Wildfire.FireBell.NoCrew", default(BrigadeActivity).Message(BellStandby.NoCrew, 0, true));
        Assert.Equal("Wildfire.FireBell.Returning", new BrigadeActivity(0, 0, 1).Message(BellStandby.NoCrew, 0, true));
    }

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
    public void RangeAdviceYieldsToActualCrewActivityAndKeeperChanges()
    {
        var distant = BellStandby.OutOfRange;
        Assert.Equal("Wildfire.FireBell.OutOfRange", default(BrigadeActivity).Message(distant, 0, true));
        Assert.Equal("Wildfire.FireBell.Calling", default(BrigadeActivity).Message(distant, 1, true));
        Assert.Equal("Wildfire.FireBell.Fetching", new BrigadeActivity(1, 0, 0).Message(distant, 0, true));
        Assert.Equal(BellStandby.NoKeeper, BrigadePanel.CurrentStandby(distant, BellStandby.NoKeeper, true));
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

    [Fact]
    public void BlockedKeeperReplacesArrivalMessageAndPreservesReturningCrew()
    {
        var waiting = new BrigadeReport(default, BellStandby.AwaitingKeeper, 0, false);
        Assert.Null(waiting.PostWarning);
        var blocked = waiting with { KeeperObstruction = new(null, new(36.5, 12.5, 4)) };
        Assert.Equal("Wildfire.FireBell.NoEntry", blocked.ForPanel(1).PostWarning);
        var returning = blocked with { Crew = new(0, 0, 1, WithWater: 1) };
        Assert.Equal("Wildfire.FireBell.NoEntry", returning.PostWarning);
        Assert.Equal("Wildfire.FireBell.ReturningWithWater", returning.Crew.Message(returning.Standby, 0, false));
        Assert.Null((blocked with { Standby = BellStandby.OffDuty }).PostWarning);
    }

    [Fact]
    public void OnlyASeparateCrewMessageNeedsAnExtraKeeperWarning()
    {
        var report = new BrigadeReport(default, BellStandby.NoKeeper, 1, false);
        Assert.Null(report.PostWarning);
        var returning = report with { Crew = new(0, 0, 1, WithWater: 1) };
        Assert.Equal("Wildfire.FireBell.NoKeeper", returning.PostWarning);
        Assert.Equal("Wildfire.FireBell.ReturningWithWater", returning.Crew.Message(returning.Standby, 1, false));
        foreach (var state in new[] { BellStandby.Watching, BellStandby.NoVolunteer, BellStandby.NoCrew, BellStandby.Error })
            Assert.Null((returning with { Standby = state }).PostWarning);
    }

    [Fact]
    public void OnlyPendingTankPickupsCountTowardTheTankLabel()
    {
        var tank = new BrigadeActivity().Include(BorrowedDutyPhase.FetchingWater, fromTank: true);
        Assert.Equal("Wildfire.FireBell.FetchingTank", tank.Message(BellStandby.NoVolunteer, 0, true));
        var mixed = tank.Include(BorrowedDutyPhase.AwaitingCredit)
            .Include(BorrowedDutyPhase.Returning, hasWater: true);
        Assert.Equal(2, mixed.Fetching);
        Assert.Equal(1, mixed.FromTanks);
        Assert.Equal("Wildfire.FireBell.CrewWithWater", mixed.Message(BellStandby.NoVolunteer, 0, true));
        Assert.Equal(0, new BrigadeActivity().Include(BorrowedDutyPhase.ApproachingFire, fromTank: true).FromTanks);
        Assert.Equal("Wildfire.Brigade.FetchTank", BucketDuty.Fetch.Message(fromTank: true));
        Assert.Equal("Wildfire.Brigade.Deliver", BucketDuty.Deliver.Message(fromTank: true));
    }

    [Fact]
    public void AWaitingBucketStaysBlueWithoutAnActiveTrip()
    {
        Assert.Equal("Wildfire.Brigade.Holding", BucketDuty.Holding.Message());
        Assert.True(BucketDuty.Holding.Full());
        Assert.Equal(BucketDuty.None, BrigadePanel.Duty(BorrowedDutyPhase.Idle, 1));
    }

    [Theory]
    [InlineData(BorrowedDutyPhase.FetchingWater, 0, "Fetch")]
    [InlineData(BorrowedDutyPhase.AwaitingCredit, 0, "Fetch")]
    [InlineData(BorrowedDutyPhase.ApproachingFire, 1, "Deliver")]
    [InlineData(BorrowedDutyPhase.AwaitingApplication, 1, "Deliver")]
    [InlineData(BorrowedDutyPhase.Returning, 1, "ReturnWater")]
    [InlineData(BorrowedDutyPhase.Returning, 0, "Return")]
    [InlineData(BorrowedDutyPhase.Idle, 0, null)]
    [InlineData(BorrowedDutyPhase.ApproachingFire, 0, null)]
    [InlineData(BorrowedDutyPhase.Returning, null, null)]
    [InlineData(BorrowedDutyPhase.Returning, 2, null)]
    [InlineData(BorrowedDutyPhase.FetchingWater, 1, null)]
    public void OnlyReportWaterActuallyInEquipment(BorrowedDutyPhase phase, int? water, string? state)
    {
        Assert.Equal(state is null ? null : "Wildfire.Brigade." + state, BrigadePanel.Duty(phase, water).Message());
    }
}
