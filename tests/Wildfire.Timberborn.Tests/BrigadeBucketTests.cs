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
        Assert.Equal(0, BucketPour.Tilt(WaterPulse.Bucket.Duration));
        Assert.Equal(0, WaterPulse.Arc(0));
        Assert.Equal(1, WaterPulse.Arc(.5f));
        Assert.Equal(0, WaterPulse.Arc(1));
        foreach (float lag in new[] { 0f, .5f, 1f })
        {
            float launch = WaterPulse.Bucket.Lift + lag * WaterPulse.Bucket.Release;
            float land = launch + WaterPulse.Bucket.Flight;
            Assert.Equal(1f, BucketPour.Tilt(launch), 5);
            Assert.Equal(0f, WaterPulse.Bucket.Progress(launch, lag, false), 5);
            Assert.Equal(1f, WaterPulse.Bucket.Progress(land, lag, false), 5);
            Assert.Equal(0f, WaterPulse.Bucket.Progress(land, lag, true), 5);
            Assert.Equal(1f, WaterPulse.Bucket.Progress(land + WaterPulse.Spray, lag, true), 5);
        }
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(.032f, .53f)]
    [InlineData(.75f, .08f)]
    public void BucketMeshFollowsTheVisiblePartOfEachStream(float first, float length)
    {
        var pulse = WaterPulse.Bucket;
        float launch = pulse.Lift + first * pulse.Release;
        float release = length * pulse.Release;
        float land = launch + pulse.Flight;

        Assert.Equal((0f, 0f), BucketPour.Airborne(launch - .001f, first, length));
        // The first water is already visible before even one original segment has left.
        var leaving = BucketPour.Airborne(launch + release / 20, first, length);
        Assert.Equal(0, leaving.Front);
        Assert.Equal(.05f, leaving.Back, 5);
        Assert.Equal((0f, 1f), BucketPour.Airborne((launch + release + land) / 2, first, length));
        var landing = BucketPour.Airborne(land + release * .95f, first, length);
        Assert.Equal(.95f, landing.Front, 5);
        Assert.Equal(1, landing.Back);
        Assert.Equal((1f, 1f), BucketPour.Airborne(land + release + .001f, first, length));
    }

    [Fact]
    public void SprayerReachesTheFireWhileTheNozzleIsStillOpen()
    {
        var jet = WaterPulse.Sprayer;
        Assert.Equal(0, jet.Lift);
        Assert.True(jet.Release > jet.Impact);
        Assert.True(jet.Height < WaterPulse.Bucket.Height);
        Assert.Equal(0, jet.HalfWidth(2, 0));
        Assert.True(jet.HalfWidth(2, 1) > WaterPulse.Bucket.Spread);
        Assert.True(jet.HalfWidth(.6f, 1) < jet.HalfWidth(2, 1));
        Assert.Equal(jet.HalfWidth(2, 1), jet.HalfWidth(5, 1));
        Assert.Equal(0, jet.Progress(0, 0, false));
        Assert.Equal(1, jet.Progress(jet.Impact, 0, false));
        Assert.InRange(jet.Progress(jet.Release, 1, false), -.00001f, .00001f);
        Assert.Equal(1, jet.Progress(jet.Impact + jet.Release, 1, false), 5);
        Assert.Equal(1, jet.Progress(jet.Duration, 1, true), 5);
    }

    [Fact]
    public void PausingFreezesTheArcAndFastForwardKeepsItReadable()
    {
        Assert.Equal(.2f, WaterPulse.Advance(.2f, .1f, 0));
        Assert.Equal(.3f, WaterPulse.Advance(.2f, .1f, 1));
        Assert.Equal(.4f, WaterPulse.Advance(.2f, .1f, 3));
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
