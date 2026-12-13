namespace Wildfire.Core.Tests;

public sealed class LocalHeatTests
{
    [Fact]
    public void MeasuresHotAirAboveAndBelowWithoutLeakingIntoTheNextColumnOrStorey()
    {
        FireGrid grid = new(9, 8, 7);
        var cells = new ushort[grid.CellCount];
        cells[grid.ToIndex(2, 2, 1)] = PackedCell.SetHeat(0, 8);
        cells[grid.ToIndex(4, 4, 3)] = PackedCell.Pack(15, 3, 3, 3, 1, 7);
        cells[grid.ToIndex(4, 4, 6)] = PackedCell.SetHeat(0, 15);
        cells[grid.ToIndex(7, 4, 3)] = PackedCell.SetHeat(0, 15);
        Assert.Equal(8, LocalReadings.PeakHeat(grid, cells, 4, 4, 3));
        cells[grid.ToIndex(6, 6, 5)] = PackedCell.SetHeat(0, 13);
        Assert.Equal(13, LocalReadings.PeakHeat(grid, cells, 4, 4, 3));
    }

    [Fact]
    public void ClipsAtWorldEdgesAndDoesNotWrapRows()
    {
        FireGrid grid = new(7, 5, 1);
        var cells = new ushort[grid.CellCount];
        cells[grid.ToIndex(6, 0, 0)] = PackedCell.SetHeat(0, 15);
        Assert.Equal(0, LocalReadings.PeakHeat(grid, cells, 0, 1, 0));
        Assert.Equal(15, LocalReadings.PeakHeat(grid, cells, 6, 2, 0));
        Assert.Throws<ArgumentException>(() => LocalReadings.PeakHeat(grid, cells[..^1], 0, 1, 0));
    }
}
