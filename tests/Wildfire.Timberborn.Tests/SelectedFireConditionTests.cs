using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class SelectedFireConditionTests
{
    private static readonly ushort Pine = PackedCell.Pack(8, 0, 3, 0, 1, 0);

    [Fact]
    public void FloodAtOneEndDoesNotHideFireAtTheOtherEndOfAStockedWarehouse()
    {
        var reading = new SelectedFireCondition();
        reading.Include(PackedCell.SetWater(Pine, 2), Pine, above: false, sharedStorage: true);
        Assert.True(reading.IncludesStock);
        Assert.Null(reading.StatusKey(false));
        reading.Include(PackedCell.SetBurningLevel(Pine, 4), Pine, above: false);
        Assert.Equal("Wildfire.Condition.BurningPartlyWet", reading.StatusKey(false));
        Assert.True(reading.IncludesStock);
    }

    [Fact]
    public void SharedStockShowsDangerWithoutClaimingTheBuildingIsBurnedOut()
    {
        var reading = new SelectedFireCondition();
        reading.Include(PackedCell.SetFuel(Pine, 0), Pine, above: false, sharedStorage: true);
        Assert.Null(reading.StatusKey(false));
        reading.Include(PackedCell.SetHeat(Pine, 2), Pine, above: false, sharedStorage: true);
        Assert.Equal("Wildfire.Condition.Hot", reading.StatusKey(false));
        reading.Include(PackedCell.SetBurningLevel(Pine, 4), Pine, above: true, sharedStorage: true);
        Assert.Equal("Wildfire.Condition.Above", reading.StatusKey(false));
    }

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
    [InlineData(0, 15, 0, 5, "Hot")]
    [InlineData(3, 12, 1, 4, "Burning")]
    public void LosingAWholeLayerDoesNotHideMoreUrgentStates(int fuel, int heat, int water, int burning, string key)
    {
        var reading = new SelectedFireCondition();
        reading.Include(PackedCell.Pack(fuel, heat, 3, water, 1, burning), Pine, false);
        reading.Include(PackedCell.SetFuel(Pine, 0), Pine, true);
        Assert.Equal("Wildfire.Condition." + key, reading.StatusKey(false));
    }

    [Fact]
    public void AnIsolatedPineCanLoseOnlyItsBase()
    {
        var reading = new SelectedFireCondition();
        reading.Include(PackedCell.SetFuel(Pine, 0), Pine, false);
        reading.Include(Pine, Pine, true);
        reading.Include(Pine, Pine, true);
        Assert.Equal((16, 24), (reading.Fuel, reading.Capacity));
        Assert.Equal("Wildfire.Condition.BaseSpent", reading.StatusKey(true));
        reading.Include(Pine, Pine, false);
        Assert.Equal("Wildfire.Condition.Scorched", reading.StatusKey(true));
    }

    [Fact]
    public void SparkAdviceIsIndependentOfTheFuelGaugeAndSpecificToTheCause()
    {
        var reading = new SelectedFireCondition();
        var workshop = new NaturalIgnitionCandidate(7, NaturalIgnitionKind.FireUsingBuilding, Pine, 0, true);
        Assert.Null(reading.StatusKey(false));
        Assert.Equal("Wildfire.Spark.Workshop", reading.SparkKey(workshop));
        Assert.Equal("Wildfire.Spark.Idle", reading.SparkKey(workshop with { Active = false }));
        Assert.Null(reading.SparkKey(null));

        var plant = workshop with { Kind = NaturalIgnitionKind.DeadVegetation };
        reading.Include(Pine, Pine, false);
        Assert.Equal("Wildfire.Spark.Dead", reading.SparkKey(plant));
        Assert.Null(reading.SparkKey(plant with { Active = false }));
        Assert.Null(reading.SparkKey(plant with { SoilMoisture = float.NaN }));
        Assert.Equal("Wildfire.Spark.Irrigated", reading.SparkKey(plant with { SoilMoisture = .1f }));
        Assert.Equal("Wildfire.Spark.Wet", reading.SparkKey(plant with { Cell = PackedCell.SetWater(Pine, 1) }));
    }

    [Fact]
    public void FireAboveOrInSharedMaterialTakesPriorityOverPrevention()
    {
        var reading = new SelectedFireCondition();
        var wet = PackedCell.SetWater(Pine, 1);
        var fire = PackedCell.Pack(4, 8, 3, 1, 1, 1);
        var workshop = new NaturalIgnitionCandidate(7, NaturalIgnitionKind.FireUsingBuilding, fire, 0, false);
        Assert.Null(reading.SparkKey(workshop));
        reading.Include(wet, Pine, false);
        reading.Include(fire, Pine, true);
        Assert.Null(reading.SparkKey(workshop with { Cell = wet, Active = true }));
        Assert.Equal("Wildfire.Condition.AboveWet", reading.StatusKey(false));
    }

    [Fact]
    public void APartlyFloodedWorkshopCanStillThrowSparksAtItsDryTile()
    {
        var reading = new SelectedFireCondition();
        reading.Include(PackedCell.SetWater(Pine, 1), Pine, false);
        reading.Include(Pine, Pine, false);
        Assert.Equal("Wildfire.Condition.PartlyWet", reading.StatusKey(false));
        Assert.Equal("Wildfire.Spark.Workshop", reading.SparkKey(
            new NaturalIgnitionCandidate(7, NaturalIgnitionKind.FireUsingBuilding, Pine, 0, true)));
        reading.Include(PackedCell.SetFuel(Pine, 0), Pine, true);
        Assert.Equal("Wildfire.Condition.PartlyWetRemains", reading.StatusKey(false));
        reading.Include(PackedCell.Pack(4, 8, 3, 0, 1, 1), Pine, true);
        Assert.Equal("Wildfire.Condition.AbovePartlyWet", reading.StatusKey(false));
    }

    [Fact]
    public void WaterOnSpentCellsCannotMakeTheRemainingFuelLookWet()
    {
        var reading = new SelectedFireCondition();
        var spent = PackedCell.Pack(0, 0, 3, 3, 1, 0);
        reading.Include(Pine, Pine, false);
        reading.Include(spent, Pine, false);
        Assert.Equal("Wildfire.Condition.Scorched", reading.StatusKey(false));
        reading.Include(spent, Pine, true);
        reading.Include(Pine, Pine, true);
        Assert.Equal("Wildfire.Condition.Scorched", reading.StatusKey(false));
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
