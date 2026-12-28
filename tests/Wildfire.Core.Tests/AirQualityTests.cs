namespace Wildfire.Core.Tests;

public sealed class AirQualityTests
{
    [Fact]
    public void SteamAndContaminatedAshDoNotCountAsAirborneSmoke()
    {
        var cells = new[] { new WildfireTransportFieldState(7, 0, 7, 3, 7, true).Pack() };
        Assert.Equal((0, 0), LocalReadings.AirQuality(new(1, 1, 1), cells, 0, 0, 0));
    }

    [Fact]
    public void SaturatingOneChannelStillLeavesTheOtherToMeasure()
    {
        uint dense = new WildfireTransportFieldState(0, 7, 0, 0, 0, false).Pack();
        uint toxic = new WildfireTransportFieldState(0, 1, 7, 0, 0, false).Pack();
        var grid = new FireGrid(2, 1, 1);
        Assert.Equal((7, 7), LocalReadings.AirQuality(grid, [dense, toxic], 0, 0, 0));
        Assert.Equal((7, 7), LocalReadings.AirQuality(grid, [toxic, dense], 0, 0, 0));
    }

    [Fact]
    public void CleanSmokeAndTaintedSmokeCanTripIndependentCircuits()
    {
        FireGrid grid = new(5, 5, 5);
        var cells = new uint[grid.CellCount];
        cells[grid.ToIndex(0, 0, 0)] = new WildfireTransportFieldState(0, 6, 0, 0, 0, false).Pack();
        cells[grid.ToIndex(1, 1, 3)] = new WildfireTransportFieldState(0, 7, 7, 0, 0, false).Pack();
        Assert.Equal((6, 0), LocalReadings.AirQuality(grid, cells, 1, 1, 0));
        cells[grid.ToIndex(3, 3, 2)] = new WildfireTransportFieldState(0, 1, 5, 0, 0, false).Pack();
        Assert.Equal((6, 5), LocalReadings.AirQuality(grid, cells, 1, 1, 0));
        Assert.Equal((7, 7), LocalReadings.AirQuality(grid, cells, 1, 1, 1));
        Assert.Throws<ArgumentException>(() => LocalReadings.AirQuality(grid, cells[..^1], 1, 1, 1));
    }
}
