using Wildfire.Research;

namespace Wildfire.Timberborn.Tests;

public class BucketRouteTests
{
    private readonly BucketRoute route=new(12,2,1);

    [Fact]
    public void OneCarrierMakesTheSameRoundTripsUnderEitherPlan()
    {
        Assert.Equal(new double[]{14,34,54},route.Runners(1,3));
        Assert.Equal(route.Runners(1,30),route.Relay(1,30,1,1));
    }

    [Fact]
    public void RunnersQueueAtTapThenWaitForTheirOwnReturn()
    {
        Assert.Equal(new double[]{14,15,16,34,35,36},route.Runners(3,6));
    }

    [Fact]
    public void RelayAccountsForRemovingTravelAndBothEndsOfASwap()
    {
        // Two five-tile legs and one two-tile handoff. Both workers have
        // to travel back empty before accepting the next bucket.
        Assert.Equal(new double[]{13,22.5,32},route.Relay(2,3,2,1));
        Assert.Equal(new double[]{15,26,37},route.Relay(2,3,0,1));
    }

    [Fact]
    public void StationaryLineCannotReceiveWhilePouringOrPassing()
    {
        Assert.Equal(new double[]{14,16,18},route.Relay(13,3,1,1));
        Assert.Throws<ArgumentException>(()=>route.Relay(14,3,1,1));
    }
}
