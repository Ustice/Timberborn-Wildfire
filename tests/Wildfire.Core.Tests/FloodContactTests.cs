namespace Wildfire.Core.Tests;

public sealed class FloodContactTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ContactOnlyRestoresWaterEvenOnBurningFuel(int water)
    {
        ushort fire = PackedCell.Pack(7, 14, 3, water, 1, 6);
        Assert.Equal(new FireSimChange(42, SetWater: 3), FloodContact.WetFuel(42, fire, 3, []));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(.00310930423, 0)]
    [InlineData(.0099, 0)]
    [InlineData(.01, 1)]
    [InlineData(.04470428, 1)]
    [InlineData(.05, 2)]
    [InlineData(.09116, 2)]
    [InlineData(.1, 3)]
    [InlineData(1, 3)]
    public void SubmergedDepthDeterminesIntakePerStep(double overlap, int expected) =>
        Assert.Equal(expected, FloodContact.Uptake(overlap));

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 1, 2)]
    [InlineData(2, 2, 3)]
    public void ContactAccumulatesWithoutChangingHeatOrFuel(int water, byte uptake, byte expected)
    {
        ushort fire = PackedCell.Pack(7, 14, 3, water, 1, 6);
        Assert.Equal(new FireSimChange(42, SetWater: expected), FloodContact.WetFuel(42, fire, uptake, []));
    }

    [Fact]
    public void IgnoreSpentNonMaterialAndSaturatedCells()
    {
        Assert.Null(FloodContact.WetFuel(0, PackedCell.Pack(0, 5, 3, 0, 1, 0), 3, []));
        Assert.Null(FloodContact.WetFuel(0, PackedCell.Pack(8, 0, 3, 0, 0, 0), 3, []));
        Assert.Null(FloodContact.WetFuel(0, PackedCell.Pack(4, 5, 3, 3, 1, 0), 3, []));
    }
}
