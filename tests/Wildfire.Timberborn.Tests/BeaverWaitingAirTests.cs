using Wildfire.Core;
using Wildfire.Timberborn.Beavers;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Timberborn.Tests;

public sealed class BeaverWaitingAirTests
{
    [Fact]
    public void DiagonalAirMatchesResidentExposureForEveryTransportBand()
    {
        var grid = new FireGrid(3, 3, 2);
        var air = new uint[grid.CellCount];
        var cells = BeaverNeighborhood.CellsAround(grid, 1, 1, 0);
        for (byte steam = 0; steam < 8; steam++)
        for (byte smoke = 0; smoke < 8; smoke++)
        for (byte taint = 0; taint < 8; taint++)
        {
            air[0] = new WildfireTransportFieldState(steam, smoke, taint, 0, 0, false).Pack();
            var exposure = new NeighborhoodExposure();
            foreach (int index in cells)
                exposure.Include(TimberbornComputeFireSimulator.ProjectReading(0, air[index], FireSimParameters.Default));
            var sample = exposure.Classify(new("resident", 1, 1, 0), cells);
            Assert.Equal(!sample.HasRespiratoryExposure, BeaverNeighborhood.Breathable(grid, air, 1, 1, 0));
        }
    }

    [Fact]
    public void AtEdgeOnlyCheckThisFloorAndRequireKnownAir()
    {
        var grid = new FireGrid(2, 2, 2);
        var air = new uint[grid.CellCount];
        air[grid.ToIndex(1, 1, 1)] = new WildfireTransportFieldState(0, 7, 0, 0, 0, false).Pack();
        Assert.True(BeaverNeighborhood.Breathable(grid, air, 0, 0, 0));
        Assert.False(BeaverNeighborhood.Breathable(grid, air, 0, 0, 1));
        Assert.False(BeaverNeighborhood.Breathable(grid, air, -1, 0, 0));
        Assert.False(BeaverNeighborhood.Breathable(grid, Array.Empty<uint>(), 0, 0, 0));
    }
}
