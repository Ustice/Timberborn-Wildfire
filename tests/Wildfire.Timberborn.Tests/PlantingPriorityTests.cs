using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tests;

public sealed class PlantingPriorityTests
{
    [Fact]
    public void FailedApproachYieldsToOrdinaryPlantingButTheGrowingPlantCanStillGetAsh()
    {
        var orders = new FertilizerOrders();
        const int cell = 12;
        Assert.False(orders.MayPairWithPlanting(cell));
        orders.Add(cell);
        Assert.False(orders.MayPairWithPlanting(cell));
        orders.Add(cell, maintain: true);
        Assert.True(orders.MayPairWithPlanting(cell));

        using (var attempt = orders.TryClaim(cell)!)
            attempt.Report(FertilizerProgress.Blocked);
        Assert.False(orders.MayPairWithPlanting(cell));

        using var visit = orders.TryClaim(cell)!;
        visit.Report(FertilizerProgress.Delivering);
        visit.Complete();
        Assert.True(orders.Maintained(cell));
        Assert.True(orders.MayPairWithPlanting(cell));
    }
}
