namespace Wildfire.Core.Tests;

public sealed class FieldColumnsTests
{
    private static bool Open(int x, int y, int z) => false;

    [Fact]
    public void BuriedHeatDoesNotHideAnExposedReadingInTheSameColumn()
    {
        FireGrid grid = new(2, 1, 3);
        var cells = new ushort[grid.CellCount];
        cells[0] = cells[1] = cells[4] = PackedCell.SetHeat(0, 15);
        cells[2] = PackedCell.SetHeat(0, 4);
        var view = new FieldColumns();
        view.SampleHeat(grid, cells, 2, (_, _, z) => z != 1);
        Assert.Equal(new FieldColumns.Reading(0, 0, 1, 4), Assert.Single(view.Readings));
        Assert.Equal(2, view.PeakCellIndex);
        Assert.Equal(4, view.ValueAt(0, 0));
        Assert.Equal(0, view.ValueAt(1, 0));
        Assert.Equal(0, view.ValueAt(2, -1));
        view.SampleHeat(grid, cells, -1, Open);
        Assert.Null(view.PeakCellIndex);
        Assert.Equal(0, view.ValueAt(0, 0));
    }

    [Fact]
    public void CutawayIncludesTheChosenFloorAndExposesHeatUnderARoof()
    {
        FireGrid grid = new(3, 2, 6);
        var cells = new ushort[grid.CellCount];
        cells[grid.ToIndex(2, 1, 1)] = PackedCell.SetHeat(0, 6);
        cells[grid.ToIndex(2, 1, 3)] = PackedCell.SetHeat(0, 13);
        cells[grid.ToIndex(2, 1, 4)] = PackedCell.SetHeat(0, 13);
        cells[grid.ToIndex(2, 1, 5)] = PackedCell.SetHeat(0, 2);
        var view = new FieldColumns();
        view.SampleHeat(grid, cells, int.MaxValue, Open);
        Assert.Equal(new FieldColumns.Reading(2, 1, 4, 13), Assert.Single(view.Readings));
        Assert.Equal(grid.ToIndex(2, 1, 4), view.PeakCellIndex);
        Assert.Equal(LocalReadings.PeakHeat(grid, cells, 2, 1, 3), view.Peak);
        view.SampleHeat(grid, cells, 1, Open);
        Assert.Equal(new FieldColumns.Reading(2, 1, 1, 6), Assert.Single(view.Readings));
        Assert.Equal(6, view.Peak);
        Assert.Equal(grid.ToIndex(2, 1, 1), view.PeakCellIndex);
        view.SampleHeat(grid, cells, 0, Open);
        Assert.Empty(view.Readings);
        Assert.Equal(0, view.Peak);
        Assert.Null(view.PeakCellIndex);
    }

    [Fact]
    public void SharedScanChecksEachCandidateOnceAndKeepsFlamesWithoutHeat()
    {
        var heat = new FieldColumns();
        var fire = new FieldColumns();
        var grid = new FireGrid(1, 1, 5);
        ushort[] cells = [
            PackedCell.Pack(2, 8, 0, 0, 0, 2),
            PackedCell.Pack(0, 9, 0, 0, 0, 7),
            PackedCell.Pack(2, 5, 0, 0, 0, 1),
            PackedCell.Pack(2, 15, 0, 0, 0, 7),
            PackedCell.Pack(2, 0, 0, 0, 0, 6)
        ];
        List<int> visits = [];
        heat.SampleHeat(grid, cells, 4, (_, _, z) =>
        {
            visits.Add(z);
            return z == 3;
        }, fire);

        Assert.Equal(new[] { 0, 1, 3, 4 }, visits);
        Assert.Equal(new FieldColumns.Reading(0, 0, 1, 9), Assert.Single(heat.Readings));
        Assert.Equal(new FieldColumns.Reading(0, 0, 4, 6), Assert.Single(fire.Readings));
        Assert.Null(fire.FireAboveCutaway);
        Assert.Throws<ArgumentException>(() => heat.SampleHeat(grid, cells, 0, Open, heat));
    }

    [Fact]
    public void FireIgnoresSpentFlashesAndShowsTheStrongestExposedFueledFlame()
    {
        FireGrid grid = new(1, 1, 5);
        ushort[] cells = {
            PackedCell.SetHeat(0, 15),
            PackedCell.Pack(0, 15, 3, 0, 1, 7),
            PackedCell.Pack(3, 8, 3, 0, 1, 2),
            PackedCell.Pack(2, 9, 3, 0, 1, 5),
            PackedCell.Pack(2, 11, 3, 0, 1, 6)
        };
        var view = new FieldColumns();
        view.SampleFire(grid, cells, 4, (_, _, z) => z == 4);
        Assert.Equal(new FieldColumns.Reading(0, 0, 3, 5), Assert.Single(view.Readings));
        view.SampleFire(grid, cells, 2, Open);
        Assert.Equal(2, view.PeakCellIndex);
        Assert.Null(view.FireAboveCutaway);
        view.SampleFire(grid, cells, 1, Open);
        Assert.Empty(view.Readings);
        Assert.Null(view.PeakCellIndex);
        Assert.Equal(2, view.FireAboveCutaway);
        view.SampleFire(grid, cells, 0, (_, _, z) => z == 2);
        Assert.Equal(3, view.FireAboveCutaway);
        view.SampleHeat(grid, cells, 1, Open);
        Assert.Null(view.FireAboveCutaway);
        Assert.Equal(15, view.Peak);
    }

    [Fact]
    public void AirAndResidualHeatCountEvenWithoutFlamesAndClearAfterCooling()
    {
        FireGrid grid = new(2, 3, 2);
        var cells = new ushort[grid.CellCount];
        cells[1] = PackedCell.Pack(15, 0, 3, 3, 1, 7);
        cells[2] = PackedCell.SetHeat(0, 1);
        cells[11] = PackedCell.SetHeat(0, 15);
        var view = new FieldColumns();
        view.SampleHeat(grid, cells, 1, Open);
        Assert.Equal(new[] { new FieldColumns.Reading(0, 1, 0, 1), new FieldColumns.Reading(1, 2, 1, 15) }, view.Readings);
        Assert.Equal(15, view.Peak);
        Assert.Equal(11, view.PeakCellIndex);
        cells[2] = cells[11] = 0;
        view.SampleHeat(grid, cells, 1, Open);
        Assert.Empty(view.Readings);
        Assert.Equal(0, view.Peak);
        Assert.Null(view.PeakCellIndex);
        Assert.Throws<ArgumentException>(() => view.SampleHeat(grid, cells[..^1], 1, Open));
    }
}
