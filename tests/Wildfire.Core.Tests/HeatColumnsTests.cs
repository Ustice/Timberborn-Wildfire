namespace Wildfire.Core.Tests;

public sealed class HeatColumnsTests
{
    [Fact]
    public void CutawayIncludesTheChosenFloorAndExposesHeatUnderARoof()
    {
        FireGrid grid = new(3, 2, 6);
        var cells = new ushort[grid.CellCount];
        cells[grid.ToIndex(2, 1, 1)] = PackedCell.SetHeat(0, 6);
        cells[grid.ToIndex(2, 1, 3)] = PackedCell.SetHeat(0, 13);
        cells[grid.ToIndex(2, 1, 4)] = PackedCell.SetHeat(0, 13);
        cells[grid.ToIndex(2, 1, 5)] = PackedCell.SetHeat(0, 2);
        var view = new HeatColumns();
        view.Sample(grid, cells, int.MaxValue);
        Assert.Equal(new HeatColumns.Reading(2, 1, 4, 13), Assert.Single(view.Readings));
        Assert.Equal(LocalReadings.PeakHeat(grid, cells, 2, 1, 3), view.Peak);
        view.Sample(grid, cells, 1);
        Assert.Equal(new HeatColumns.Reading(2, 1, 1, 6), Assert.Single(view.Readings));
        Assert.Equal(6, view.Peak);
        view.Sample(grid, cells, 0);
        Assert.Empty(view.Readings);
        Assert.Equal(0, view.Peak);
    }

    [Fact]
    public void AirAndResidualHeatCountEvenWithoutFlamesAndClearAfterCooling()
    {
        FireGrid grid = new(2, 3, 2);
        var cells = new ushort[grid.CellCount];
        cells[1] = PackedCell.Pack(15, 0, 3, 3, 1, 7);
        cells[2] = PackedCell.SetHeat(0, 1);
        cells[11] = PackedCell.SetHeat(0, 15);
        var view = new HeatColumns();
        view.Sample(grid, cells, 1);
        Assert.Equal(new[] { new HeatColumns.Reading(0, 1, 0, 1), new HeatColumns.Reading(1, 2, 1, 15) }, view.Readings);
        Assert.Equal(15, view.Peak);
        cells[2] = cells[11] = 0;
        view.Sample(grid, cells, 1);
        Assert.Empty(view.Readings);
        Assert.Equal(0, view.Peak);
        Assert.Throws<ArgumentException>(() => view.Sample(grid, cells[..^1], 1));
    }
}
