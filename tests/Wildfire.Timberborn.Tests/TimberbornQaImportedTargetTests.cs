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
