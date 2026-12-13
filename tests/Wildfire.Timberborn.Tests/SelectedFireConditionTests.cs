using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class SelectedFireConditionTests
{
    private static readonly ushort Pine = PackedCell.Pack(8, 0, 3, 0, 1, 0);

    [Fact]
    public void WarnAboutFireAboveWetWoodEvenIfTheBaseIsHot()
    {
        var reading = new SelectedFireCondition();
        reading.Include(PackedCell.Pack(4, 8, 3, 2, 1, 0), Pine, false);
        reading.Include(PackedCell.Pack(0, 3, 3, 0, 1, 0), Pine, true);
        reading.Include(PackedCell.Pack(5, 12, 3, 0, 1, 7), Pine, true);
        Assert.Equal(9, reading.Fuel);
        Assert.Equal(24, reading.Capacity);
        Assert.Equal("Wildfire.Condition.AboveWet", reading.StatusKey(true));
    }

    [Theory]
    [InlineData(4, 0, 3, 0, "WetRemains")]
    [InlineData(4, 0, 0, 0, "Remains")]
    [InlineData(4, 5, 3, 0, "Hot")]
    [InlineData(0, 0, 0, 0, "Spent")]
    [InlineData(3, 12, 1, 4, "Burning")]
    public void LosingAWholeLayerDoesNotHideMoreUrgentStates(int fuel, int heat, int water, int burning, string key)
    {
        var reading = new SelectedFireCondition();
        reading.Include(PackedCell.Pack(fuel, heat, 3, water, 1, burning), Pine, false);
        reading.Include(PackedCell.SetFuel(Pine, 0), Pine, true);
        Assert.Equal("Wildfire.Condition." + key, reading.StatusKey(false));
    }

    [Fact]
    public void DryUndamagedBuildingsDoNotGetAPermanentRow()
    {
        var reading = new SelectedFireCondition();
        Assert.Null(reading.StatusKey(true));
        reading.Include(Pine, Pine, false);
        Assert.Null(reading.StatusKey(false));
        Assert.Equal("Wildfire.Condition.Dry", reading.StatusKey(true));
        reading.Include(PackedCell.SetFuel(Pine, 15), Pine, true);
        Assert.Null(reading.StatusKey(true));
    }
}
