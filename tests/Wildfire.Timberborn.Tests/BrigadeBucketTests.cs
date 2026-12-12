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
