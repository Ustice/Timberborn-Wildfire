namespace Wildfire.Core.Tests;

public sealed class GroundScorchTests
{
    [Fact]
    public void DryGroundDarkensWithoutFuelEvenAtConstantHeatAndPersistsAfterClearing()
    {
        var scorch = new GroundScorch();
        ushort hot = PackedCell.Pack(0, 12, 0, 0, 0, 0);
        ushort[] field = [hot, hot, PackedCell.SetWater(hot, 1), PackedCell.SetHeat(hot, 1)];
        CellDelta[] changes = [new(0,0,hot), new(0,0,hot), new(1,0,hot), new(2,0,field[2]), new(3,0,field[3])];
        scorch.Advance(changes, field, 5, i => i != 1);
        Assert.Equal(new ScorchMark(0, 1), Assert.Single(scorch.Cells));
        var loaded = new GroundScorch();
        Assert.True(loaded.Restore(scorch.Encode()!, 4));
        for (int i = 0; i < 6; i++) loaded.Advance([], field, 5, _ => true);
        Assert.Equal(new ScorchMark(0, 6), Assert.Single(loaded.Cells));
        Guid tree = Guid.NewGuid();
        loaded.Record(tree, 0);
        loaded.Remove(tree);
        field[0] = 0;
        loaded.Advance([], field, 5, _ => true);
        Assert.Equal(new ScorchMark(0, 6), Assert.Single(loaded.Cells));
        loaded.Advance([], field, 6, _ => true);
        Assert.Equal(new ScorchMark(0, 5), Assert.Single(loaded.Cells));
        loaded.Advance([], field, 11, _ => true);
        Assert.Empty(loaded.Cells);
        Assert.Null(loaded.Encode());
    }

    [Fact]
    public void SustainedHeatBesideTheFireLeavesOnlyALightStainAndPreservesDeeperCharring()
    {
        var scorch = new GroundScorch();
        ushort edge = PackedCell.SetHeat(0, 2);
        ushort flame = PackedCell.SetHeat(0, 15);
        ushort[] field = [edge, flame];
        scorch.Advance([new(0, 0, edge), new(1, 0, flame)], field, 1, _ => true);
        for (int i = 0; i < 5; i++) scorch.Advance([], field, 1, _ => true);
        field[1] = edge;
        for (int i = 0; i < 200; i++) scorch.Advance([], field, 1, _ => true);
        Assert.Contains(new ScorchMark(0, 2), scorch.Cells);
        Assert.Contains(new ScorchMark(1, 6), scorch.Cells);
        scorch.Advance([], [0, 0], 1, _ => true);
        scorch.Advance([], [0, 0], 3, _ => true);
        Assert.Equal(new ScorchMark(1, 4), Assert.Single(scorch.Cells));
    }

    [Fact]
    public void RejectsOutOfMapMarksAndReusesUnchangedGeometry()
    {
        var scorch = new GroundScorch();
        ushort warm = PackedCell.SetHeat(0, 5);
        scorch.Advance([new(1,0,warm)], [0,warm], 3, _ => true);
        var cached = scorch.Cells;
        scorch.Advance([], [0,warm], 3, _ => true);
        Assert.Same(cached, scorch.Cells);
        var loaded = new GroundScorch();
        Assert.False(loaded.Restore(scorch.Encode()!, 1));
        Assert.False(loaded.Restore("bad", 1));
        Assert.Empty(loaded.Cells);
    }

    [Theory]
    [InlineData(15, 10, 0, 150)]
    [InlineData(15, 24, .25f, 8)]
    [InlineData(15, 25, 0, 0)]
    [InlineData(30, 25, .5f, 145)]
    public void DepositShowsTimeUntilNextUnitIsLost(int interval, int day, float progress, int left)
    {
        var ash = new AshDepositReading(3, interval == 30, 10, interval, Fertilized: false);
        Assert.Equal(left, ash.TenthsRemaining(day, progress));
    }
}
