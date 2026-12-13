namespace Wildfire.Core.Tests;

public sealed class PassiveDryingTests
{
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
