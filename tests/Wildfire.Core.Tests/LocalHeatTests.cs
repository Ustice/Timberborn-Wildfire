namespace Wildfire.Core.Tests;

public sealed class LocalHeatTests
{
    [Fact]
    public void MaximumHeatDoesNotHideFireElsewhereAndSpentFlamesDoNotTrigger()
    {
        FireGrid grid = new(6, 5, 5);
        var cells = new ushort[grid.CellCount];
        cells[0] = PackedCell.SetHeat(0, 15);
        cells[1] = PackedCell.Pack(0, 12, 2, 0, 0, 7);
        cells[grid.ToIndex(5, 4, 4)] = PackedCell.Pack(12, 9, 2, 0, 0, 7);
        int Peak() => LocalReadings.ThermalPeaks(grid, cells, 2, 2, 2, (_, _, _) => false).Flame;
        Assert.Equal(0, Peak());
        cells[2] = PackedCell.Pack(1, 10, 1, 0, 0, 1);
        cells[grid.ToIndex(4, 4, 4)] = PackedCell.Pack(9, 8, 3, 0, 0, 5);
        Assert.Equal(5, Peak());
    }

    [Fact]
    public void BuriedMaximumDoesNotMaskAnExposedReadingOrEndTheSearchEarly()
    {
        FireGrid grid = new(6, 4, 5);
        var cells = new ushort[grid.CellCount];
        cells[0] = PackedCell.SetHeat(0, 15);
        cells[grid.ToIndex(4, 3, 4)] = PackedCell.Pack(8, 7, 2, 0, 1, 0);
        cells[grid.ToIndex(5, 3, 4)] = PackedCell.SetHeat(0, 14);
        Assert.Equal((7, 15), LocalReadings.HeatPeaks(grid, cells, 2, 2, 2, (_, _, z) => z == 0));
        Assert.Equal((0, 15), LocalReadings.HeatPeaks(grid, cells, 0, 0, 0, (_, _, z) => z == 0));
        Assert.Equal((15, 15), LocalReadings.HeatPeaks(grid, cells, 0, 0, 0, (_, _, _) => false));
    }

    [Fact]
    public void SensorAndHeatViewAgreeInsideTheSameFootprintAcrossTerrainChanges()
    {
        FireGrid grid = new(5, 5, 5);
        var cells = new ushort[grid.CellCount];
        cells[grid.ToIndex(3, 4, 1)] = PackedCell.SetHeat(0, 14);
        cells[grid.ToIndex(4, 4, 4)] = PackedCell.SetHeat(0, 7);
        var view = new FieldColumns();
        foreach (int floor in new[] { 2, 0, 5 })
        {
            bool Buried(int x, int y, int z) => z < floor;
            view.SampleHeat(grid, cells, 4, Buried);
            var reading = LocalReadings.HeatPeaks(grid, cells, 2, 2, 2, Buried);
            Assert.Equal(view.Peak, reading.Exposed);
            Assert.Equal(14, reading.IncludingGround);
        }
    }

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
