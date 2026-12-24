using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Theory]
    [InlineData("tree", 0)]
    [InlineData("center-tree", 3)]
    [InlineData("contaminated-tree", 5)]
    [InlineData("tainted-ash", 5)]
    [InlineData("clean", 0)]
    [InlineData("tainted", 5)]
    [InlineData("water", 1)]
    public void ImportedTargetsRankOnlyEligibleCellsForEachCommand(string command, int expected)
    {
        var simulator = new RecordingFireSimulator(8, 1, 1);
        var soil = new TimberbornTerrainAdapter();
        using var fire = CreateInitializedFireSystem(simulator,
            CreateBurnDurationSource(0, 0, 0, 15),
            soil.CreateSource(1, 0, 0, true, soilContamination: 1),
            CreateBurnDurationSource(1, 0, 0, 15),
            soil.CreateSource(3, 0, 0, true, soilContamination: 7),
            CreateBurnDurationSource(3, 0, 0, 4),
            CreateBurnDurationSource(4, 0, 0, 12),
            soil.CreateSource(5, 0, 0, true, soilContamination: 7),
            CreateBurnDurationSource(5, 0, 0, 9),
            soil.CreateSource(7, 0, 0, true, soilContamination: 7),
            CreateBurnDurationSource(7, 0, 0, 9));

        var controller = fire.Qa;
        int Queue() => command switch
        {
            "water" => controller.QueueWaterSuppressionQaStimulus("contaminated-tree").CellIndex,
            "clean" or "tainted" => controller.QueueAshWaterQaStimulus(command).CellIndex,
            _ => controller.QueueQaDeltaStimulus(command).CellIndex,
        };

        Assert.Equal(expected, Queue());
        fire.Initialize(new FireGrid(8, 1, 1), [
            soil.CreateSource(6, 0, 0, true, soilContamination: 7),
            CreateBurnDurationSource(6, 0, 0, 4)]);
        Assert.Equal(6, Queue());
    }
}

public sealed class QaImportedTargetRankingTests
{
    private static readonly FireGrid Grid = new(6, 4, 2);

    private static TimberbornImportedFieldTarget Tree(int cell, byte soil, int fuel, int water = 0)
    {
        var (x, y, z) = Grid.FromIndex(cell);
        return new(cell, x, y, z, WildfireMaterialClass.Tree, (uint)cell,
            PackedCell.Pack(fuel, 0, 3, water, 1, 0), soil);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrderOfImportCannotChooseTheWinnerOfARankTie(bool reverse)
    {
        // The center lies between eight cells. The strongest contamination
        // is saturated, so only the dry ash and ignition probes can use it.
        TimberbornImportedFieldTarget[] cells =
        [
            Tree(39, 7, 13, water: 3), Tree(8, 7, 13, water: 3),
            Tree(38, 7, 10), Tree(9, 7, 10), Tree(5, 7, 2),
            Tree(1, 2, 15), Tree(0, 0, 15)
        ];
        if (reverse) Array.Reverse(cells);
        var targets = new QaImportedTargets(cells);

        Assert.Equal(0, targets.Ignition(Grid, "tree").CellIndex);
        Assert.Equal(8, targets.Ignition(Grid, "center-tree").CellIndex);
        Assert.Equal(8, targets.Ignition(Grid, "contaminated-tree").CellIndex);
        Assert.Equal(8, targets.TaintedAsh("tainted-ash").CellIndex);
        Assert.Equal(1, targets.WaterSuppression("contaminated-tree").CellIndex);
        Assert.Equal(0, targets.AshWater("clean").CellIndex);
        Assert.Equal(9, targets.AshWater("tainted").CellIndex);
    }

    [Fact]
    public void ACloserTreeBeatsAnEarlierCellEvenAcrossFloors()
    {
        var targets = new QaImportedTargets([Tree(0, 7, 15), Tree(1, 7, 15), Tree(38, 0, 1)]);
        Assert.Equal(38, targets.Ignition(Grid, "center-tree").CellIndex);
    }

    [Fact]
    public void SaturatedFuelCannotStandInForAMissingWaterTarget()
    {
        var targets = new QaImportedTargets([Tree(2, 7, 15, water: 3), Tree(1, 7, 0)]);
        Assert.Throws<InvalidOperationException>(() => targets.WaterSuppression("tree"));
        Assert.Throws<InvalidOperationException>(() => targets.AshWater("clean"));
        Assert.Throws<InvalidOperationException>(() => targets.AshWater("tainted"));
        Assert.Throws<InvalidOperationException>(() => targets.Ignition(Grid, "vegetation"));
    }
}
