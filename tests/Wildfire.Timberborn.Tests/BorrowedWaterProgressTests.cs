using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class BorrowedWaterProgressTests
{
    [Fact]
    public void EmptyReturnKeepsTheDeadlineAndIndependentRecoveryStartsANewOne()
    {
        var trip = new BorrowedDutyProgress();
        trip.BeginWater();
        Assert.Equal(FireWalkMode.Outbound, trip.WalkMode());
        trip.ArriveSource(true);
        Assert.Equal(FireWalkMode.Ignore, trip.WalkMode());
        trip.Advance(1.75f);
        trip.RequestCancel();
        trip.Return();
        Assert.Equal(FireWalkMode.Escape, trip.WalkMode());
        Assert.False(trip.TimedOut);
        trip.Advance(.25f);
        Assert.True(trip.TimedOut);
        trip.Finish();
        Assert.Equal(FireWalkMode.Ignore, trip.WalkMode());

        trip.BeginRecovery();
        Assert.Equal(FireWalkMode.Escape, trip.WalkMode());
        Assert.Equal(0, trip.Hours);
        Assert.False(trip.CancellationRequested);
    }

    [Fact]
    public void OneWaterTripCannotSkipPhysicalArrivalsOrApplyTwice()
    {
        var trip = new BorrowedDutyProgress();
        trip.BeginWater();
        Assert.Throws<InvalidOperationException>(() => trip.Loaded());
        Assert.Throws<InvalidOperationException>(() => trip.ArriveSource(false));
        trip.ArriveSource(true);
        trip.Advance(.25f); // Waiting for actual credited native volume does not restart deadline.
        trip.Loaded();
        Assert.Throws<InvalidOperationException>(() => trip.Applied());
        Assert.Throws<InvalidOperationException>(() => trip.ArriveFire(false));
        trip.ArriveFire(true);
        trip.Applied();
        Assert.Equal(BorrowedDutyPhase.Returning, trip.Phase);
        Assert.Equal(.25f, trip.Hours);
        Assert.Throws<InvalidOperationException>(() => trip.Applied());
    }
}
