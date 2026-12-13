namespace Wildfire.Core.Tests;

public sealed class PassiveDryingTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(49)]
    public void RejectsInvalidOrUnalignedDurations(int seconds) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PassiveDrying.FirstCell(0, seconds));

    [Fact]
    public void EveryColdCellGetsExactlyOneCheckPerIntervalEvenAtHighTicks()
    {
        foreach (int seconds in new[] { 1, 3 })
        {
            int steps = PassiveDrying.Interval / seconds;
            uint start = uint.MaxValue - (uint)steps + 1;
            var indices = Enumerable.Range(0, steps)
                .SelectMany(i => Enumerable.Range(PassiveDrying.FirstCell(start + (uint)i, seconds), seconds));
            Assert.Equal(Enumerable.Range(0, PassiveDrying.Interval), indices.Order());
        }
    }

    [Fact]
    public void ColdFuelApproachesAmbientWithoutAddingWaterOrRestoringFuel()
    {
        ushort cell = PackedCell.Pack(5, 0, 3, 3, 1, 0);
        Assert.Equal(new FireSimChange(3, SetWater: 2), PassiveDrying.DryFuel(3, cell, 1));
        Assert.Null(PassiveDrying.DryFuel(3, PackedCell.SetWater(cell, 1), 1));
        Assert.Null(PassiveDrying.DryFuel(3, PackedCell.SetWater(cell, 0), 3));
        Assert.Null(PassiveDrying.DryFuel(3, PackedCell.SetHeat(cell, 1), 0));
        Assert.Null(PassiveDrying.DryFuel(3, PackedCell.SetBurningLevel(cell, 1), 0));
        Assert.Null(PassiveDrying.DryFuel(3, PackedCell.SetFuel(cell, 0), 0));
    }
}
