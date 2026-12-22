using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Fact]
    public void ADepletionOnTheDeadlineWinsOverTimeoutAndHeatAccountingContinues()
    {
        var simulator = new RecordingFireSimulator(width: 4, height: 6, depth: 2);
        using var fire = CreateInitializedFireSystem(simulator, CreateBurnDurationSource(1, 3, 1, 4));
        ushort lit = PackedCell.Pack(fuel: 4, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 1);
        ushort spent = PackedCell.Pack(fuel: 0, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 0);
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(36, lit, spent)], Tick: 2));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, spent, lit)], Tick: 10));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, lit, spent)], Tick: 74));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, spent, lit)], Tick: 75));

        fire.Qa.QueueBurnDurationQaStimulus("low");
        fire.Tick();
        Assert.Equal("queued", fire.Qa.BurnDurationProofState.Status);
        fire.Tick();
        fire.Tick();
        var result = fire.Qa.BurnDurationProofState;
        Assert.Equal("depleted", result.Status);
        Assert.False(result.TimedOut);
        Assert.Equal(65u, result.ElapsedBurnTicks);
        Assert.Equal(74u, result.DepletionTick);

        fire.Tick();
        Assert.Equal(result with { SustainedHeatAppliedTicks = 4 }, fire.Qa.BurnDurationProofState);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothIgnitionCommandsFavorNearbyCellsAndBreakTiesByCellIndex(bool forceBurn)
    {
        var simulator = new RecordingFireSimulator(width: 7, height: 1, depth: 3);
        var trees = new TimberbornResourceAdapter();
        var soil = new TimberbornTerrainAdapter();
        using var fire = CreateInitializedFireSystem(simulator,
            soil.CreateSource(3, 0, 0, isSolid: true, soilContamination: 7),
            trees.CreateTreeSource(6, 0, 0, materialTargetId: 1),
            trees.CreateTreeSource(5, 0, 0, materialTargetId: 2),
            trees.CreateTreeSource(4, 0, 0, materialTargetId: 3),
            trees.CreateTreeSource(3, 0, 0, materialTargetId: 4),
            trees.CreateTreeSource(2, 0, 0, materialTargetId: 5),
            trees.CreateTreeSource(3, 0, 1, materialTargetId: 6),
            trees.CreateTreeSource(3, 0, 2, materialTargetId: 7));

        if (forceBurn) fire.Qa.QueueQaDeltaStimulus(TimberbornQaFieldTargetSelectors.ContaminatedTree);
        else fire.Qa.QueueQaSelectedTreeDeltaStimulus(new RecordingSelectedTreeTargetProvider(3));

        int[] expected = forceBurn ? [3, 2, 4, 10] : [3, 2, 4, 10, 5];
        Assert.Equal(expected, simulator.RegisteredChanges.Select(change => change.CellIndex));
        Assert.All(simulator.RegisteredChanges, change =>
        {
            Assert.Equal((byte)15, change.SetHeat);
            Assert.Equal(forceBurn ? (byte?)7 : null, change.SetBurningLevel);
            Assert.Equal(forceBurn, change.SetFuel.HasValue);
            Assert.Equal(forceBurn, change.SetWater.HasValue);
        });
    }
}
