using Wildfire.Timberborn.FireResponse;
using static Wildfire.Timberborn.FireResponse.WardenStationPresentation;

namespace Wildfire.Timberborn.Tests;

public sealed class WardenGaugeTests
{
    [Fact]
    public void EachStoredUnitAdvancesTheMarkerBetweenTheStops()
    {
        Assert.Equal(0, GaugeHeight(-1));
        Assert.Equal(0, GaugeHeight(0));
        int capacity = WardenStation.WaterCapacity;
        for (int i = 1; i <= capacity; ++i)
            Assert.Equal(.72f / capacity, GaugeHeight(i) - GaugeHeight(i - 1), 5);
        Assert.Equal(.36f, GaugeHeight(capacity / 2), 5);
        Assert.Equal(.72f, GaugeHeight(capacity + 1), 5);
    }
}
