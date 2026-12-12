using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse.Presentation;

namespace Wildfire.Timberborn.Tests;

public sealed class BrigadeBucketTests
{
    [Fact]
    public void BucketTracksTheActualEquipmentStockThroughDeliveryAndRecovery()
    {
        var trip = new BorrowedDutyProgress();
        BucketView Read(bool loaded) => BucketDisplay.For(trip.Phase, true, true, false, loaded);
        Assert.Equal(BucketView.Hidden, Read(true));
        trip.BeginWater();
        Assert.Equal(BucketView.Empty, Read(false));
        trip.ArriveSource(true);
        Assert.Equal(BucketView.Empty, Read(false));
        trip.Loaded();
        Assert.Equal(BucketView.Full, Read(true));
        trip.ArriveFire(true);
        Assert.Equal(BucketView.Full, Read(true));
        trip.Applied();
        Assert.Equal(BucketView.Empty, Read(false));
        trip.Finish();
        trip.Restore((int)BorrowedDutyPhase.Returning, 0, false);
        Assert.Equal(BucketView.Full, Read(true));
        trip.Finish();
        Assert.Equal(BucketView.Hidden, Read(true));
    }

    [Fact]
    public void OnlyAnAppliedBucketCanStartOnePour()
    {
        foreach (var before in Enum.GetValues<BucketView>())
        foreach (var after in Enum.GetValues<BucketView>())
        {
            Assert.False(BucketPour.Starts(before, after, false));
            Assert.Equal(before == BucketView.Full && after == BucketView.Empty,
                BucketPour.Starts(before, after, true));
        }
    }

    [Fact]
    public void WaterLeavesDuringTiltAndReachesTargetBeforeSpray()
    {
        Assert.Equal(0, BucketPour.Tilt(0));
        Assert.Equal(0, BucketPour.Tilt(BucketPour.Duration));
        Assert.Equal(0, BucketPour.Arc(0));
        Assert.Equal(1, BucketPour.Arc(.5f));
        Assert.Equal(0, BucketPour.Arc(1));
        foreach (float lag in new[] { 0f, .5f, 1f })
        {
            float launch = BucketPour.Lift + lag * BucketPour.Release;
            float land = launch + BucketPour.Flight;
            Assert.Equal(1f, BucketPour.Tilt(launch), 5);
            Assert.Equal(0f, BucketPour.Progress(launch, lag, false), 5);
            Assert.Equal(1f, BucketPour.Progress(land, lag, false), 5);
            Assert.Equal(0f, BucketPour.Progress(land, lag, true), 5);
            Assert.Equal(1f, BucketPour.Progress(land + BucketPour.Spray, lag, true), 5);
        }
    }

    [Fact]
    public void PausingFreezesTheArcAndFastForwardKeepsItReadable()
    {
        Assert.Equal(.2f, BucketPour.Advance(.2f, .1f, 0));
        Assert.Equal(.3f, BucketPour.Advance(.2f, .1f, 1));
        Assert.Equal(.4f, BucketPour.Advance(.2f, .1f, 3));
    }

    [Fact]
    public void JobsDeathAndUnrelatedCargoHavePriority()
    {
        foreach (var phase in Enum.GetValues<BorrowedDutyPhase>())
        {
            Assert.Equal(BucketView.Hidden, BucketDisplay.For(phase, false, true, false, true));
            Assert.Equal(BucketView.Hidden, BucketDisplay.For(phase, true, false, false, true));
            Assert.Equal(BucketView.Hidden, BucketDisplay.For(phase, true, true, true, true));
        }
    }
}
