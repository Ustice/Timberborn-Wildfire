using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BrigadeActivityTests
{
    [Fact]
    public void WatchingCannotDenyTheFireShownByTheBellsLocator()
    {
        var quiet = new BrigadeReport(default, BellStandby.Watching, 0, false);
        Assert.Equal(quiet, quiet.ForPanel(0));
        Assert.Equal(BellStandby.Rechecking, quiet.ForPanel(1).Standby);
        var vacant = quiet with { Standby = BellStandby.NoKeeper };
        Assert.Equal(vacant, vacant.ForPanel(1));
        var crew = quiet with { Crew = new BrigadeActivity(0, 1, 0) };
        Assert.Equal(crew, crew.ForPanel(1));
    }

    [Fact]
    public void BetweenTankTripsOnlyShowACompleteSurvey()
    {
        var returning = new BrigadeActivity(0, 0, 1);
        Assert.Equal("Wildfire.FireBell.Returning", returning.Message(BellStandby.Rechecking, 0, true));
        var idle = new BrigadeActivity();
        Assert.Equal("Wildfire.FireBell.Rechecking", idle.Message(BellStandby.Rechecking, 0, true));
        Assert.Equal("Wildfire.FireBell.Calling", idle.Message(BellStandby.Rechecking, 1, true));
        Assert.Equal("Wildfire.FireBell.NoStorage", idle.Message(BellStandby.NoStorage, 0, true));
    }

    [Fact]
    public void AStaleOfferCannotHideAClosedOrUnstaffedBell()
    {
        foreach (var reason in new[] { BellStandby.NoKeeper, BellStandby.Disconnected, BellStandby.AwaitingKeeper,
            BellStandby.OffDuty, BellStandby.NoEntrance })
        {
            var crew = new BrigadeActivity();
            Assert.Equal("Wildfire.FireBell." + reason, crew.Message(reason, 1, false));
            Assert.Equal("Wildfire.FireBell.ReturningWithWater",
                crew.Include(BorrowedDutyPhase.Returning, hasWater: true).Message(reason, 1, false));
        }
    }

    [Fact]
    public void DetouringIsPartOfTheDeliveryCountAndEndsAtTheLastBend()
    {
        var one = new BrigadeActivity().Include(BorrowedDutyPhase.ApproachingFire, detouring: true);
        Assert.Equal("Wildfire.FireBell.Detour", one.Message(BellStandby.NoVolunteer, 0, true));
        var direct = new BrigadeActivity().Include(BorrowedDutyPhase.ApproachingFire);
        Assert.NotEqual(direct, one);
        var mixed = one.Include(BorrowedDutyPhase.AwaitingApplication, detouring: true)
            .Include(BorrowedDutyPhase.Returning, hasWater: true);
        Assert.Equal(new BrigadeActivity(0, 2, 1, 1, 1), mixed);
        Assert.Equal("Wildfire.FireBell.CrewWithWater", mixed.Message(BellStandby.NoVolunteer, 0, true));
    }

    [Fact]
    public void DistinguishMissingConsentFromBusyWorkers()
    {
        var idle = new BrigadeActivity();
        Assert.Equal("Wildfire.FireBell.NoParticipation", idle.Message(BellStandby.NoParticipation, 0, true));
        Assert.Equal("Wildfire.FireBell.NoVolunteer", idle.Message(BellStandby.NoVolunteer, 0, true));
    }

    [Fact]
    public void ABlockedApproachExplainsAnIdleCrewWithoutHidingOtherTrips()
    {
        var idle = new BrigadeActivity();
        Assert.Equal("Wildfire.FireBell.NoApproach", idle.Message(BellStandby.NoApproach, 0, true));
        Assert.Equal("Wildfire.FireBell.Calling", idle.Message(BellStandby.NoApproach, 1, true));
        var active = idle.Include(BorrowedDutyPhase.ApproachingFire);
        Assert.Equal("Wildfire.FireBell.Delivering", active.Message(BellStandby.NoApproach, 0, true));
    }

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
        Assert.Equal("Wildfire.FireBell." + expected, activity.Message(BellStandby.Watching, 0, burning: true));
    }

    [Fact]
    public void NewFireIsVisibleWhileEverySlotIsStillHeldByAReturningVolunteer()
    {
        var full = new BrigadeActivity(0, 0, FireBellStation.BrigadeLimit);
        Assert.Equal("Wildfire.FireBell.AllReturning", full.Message(BellStandby.NoVolunteer, 0, burning: true));
        Assert.Equal("Wildfire.FireBell.Crew", full.Message(BellStandby.NoVolunteer, 0, burning: false));
        Assert.Equal("Wildfire.FireBell.Crew", full.Message(BellStandby.Watching, 0, burning: true));
        Assert.Equal("Wildfire.FireBell.Crew", full.Message(BellStandby.NoKeeper, 0, burning: true));
        Assert.Equal("Wildfire.FireBell.Crew", new BrigadeActivity(0, 0, 2).Message(BellStandby.NoVolunteer, 0, burning: true));
        Assert.Equal("Wildfire.FireBell.Crew", new BrigadeActivity(0, 1, 2).Message(BellStandby.NoVolunteer, 0, burning: true));
    }

    [Fact]
    public void StorageWarningOnWatchDoesNotSoundAnAlarmOrHideActiveVolunteers()
    {
        var activity = new BrigadeActivity();
        Assert.False(BellAlarm.Calling(BellStandby.StorageFull));
        Assert.True(BellAlarm.Calling(BellStandby.NoStorage));
        Assert.Equal("Wildfire.FireBell.StorageFull", activity.Message(BellStandby.StorageFull, 0, burning: false));
        var returning = activity.Include(BorrowedDutyPhase.Returning);
        Assert.Equal("Wildfire.FireBell.Returning", returning.Message(BellStandby.StorageFull, 0, burning: false));
    }

    [Fact]
    public void ReturningCargoIsSeparateFromBucketsHeadedToTheFire()
    {
        var crew = new BrigadeActivity()
            .Include(BorrowedDutyPhase.ApproachingFire, hasWater: true)
            .Include(BorrowedDutyPhase.Returning, hasWater: true)
            .Include(BorrowedDutyPhase.Returning, hasWater: false);
        Assert.Equal(new BrigadeActivity(0, 1, 2, 1), crew);
        Assert.Equal("Wildfire.FireBell.CrewWithWater", crew.Message(BellStandby.NoVolunteer, 0, true));
        Assert.Equal("Wildfire.FireBell.Error", crew.Message(BellStandby.Error, 0, true));
        Assert.NotEqual(crew, crew with { WithWater = 0 });
    }

    [Fact]
    public void WaterDoesNotHideAnAlarmAndDoesNotImplyAnotherTrip()
    {
        var single = new BrigadeActivity().Include(BorrowedDutyPhase.Returning, hasWater: true);
        Assert.Equal("Wildfire.FireBell.ReturningWithWater", single.Message(BellStandby.Watching, 0, false));
        var full = single.Include(BorrowedDutyPhase.Returning).Include(BorrowedDutyPhase.Returning);
        Assert.Equal("Wildfire.FireBell.AllReturningWithWater", full.Message(BellStandby.NoVolunteer, 0, true));
        var replaced = full.Include(BorrowedDutyPhase.FetchingWater);
        Assert.Equal("Wildfire.FireBell.CrewWithWater", replaced.Message(BellStandby.NoVolunteer, 0, true));
        Assert.Equal("Wildfire.FireBell.CrewWithWater", full.Message(BellStandby.NoVolunteer, 0, false));
    }

    [Fact]
    public void CountAcceptedJobsSeparatelyFromOffers()
    {
        var activity = new BrigadeActivity();
        Assert.Equal("Wildfire.FireBell.Calling", activity.Message(BellStandby.NoVolunteer, 1, burning: true));
        Assert.Equal("Wildfire.FireBell.NoKeeper", activity.Message(BellStandby.NoKeeper, 1, burning: true));
        activity = activity.Include(BorrowedDutyPhase.ApproachingFire).Include(BorrowedDutyPhase.Returning);
        Assert.Equal(new BrigadeActivity(0, 1, 1), activity);
        Assert.Equal("Wildfire.FireBell.Crew", activity.Message(BellStandby.NoStorage, 1, burning: true));
        Assert.Equal("Wildfire.FireBell.Error", activity.Message(BellStandby.Error, 1, burning: true));
    }
}
