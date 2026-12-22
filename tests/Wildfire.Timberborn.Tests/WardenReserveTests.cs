using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Tests;

public sealed class WardenReserveTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(5, 5)]
    [InlineData(20, 20)]
    [InlineData(int.MaxValue, 20)]
    public void TargetsStayWithinTheStationTank(int setting, int expected) =>
        Assert.Equal(expected, WardenReserve.Target(setting));

    [Theory]
    [InlineData(16, 5, 7, 4, 0.25f)]
    [InlineData(16, 5, 11, 0, 0f)]
    [InlineData(1, 5, 11, 0, 0f)]
    [InlineData(4, 0, 0, 4, 1f)]
    public void HaulingPriorityTracksTheUnreservedShareOfTheTarget(
        int target, int stored, int incoming, int missing, float weight)
    {
        var order = new WardenOrder(WardenEquipment.WaterId, target, stored, incoming);

        Assert.Equal(missing, order.Missing);
        Assert.Equal(weight, order.Weight);
    }

    [Theory]
    [InlineData(1, 0, 0, 1)]
    [InlineData(1, 1, 0, 0)]
    [InlineData(5, 1, 2, 2)]
    [InlineData(5, 2, 3, 0)]
    [InlineData(1, 3, 2, 0)]
    [InlineData(20, 17, 2, 1)]
    public void CarriersOnlyRequestTheShortfall(int target, int stored, int incoming, int expected) =>
        Assert.Equal(expected, WardenReserve.Missing(target, stored, incoming));
}
