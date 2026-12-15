using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class FuelReactionWindowShaderTests
{
    [UnityShaderFact]
    public void IsolatedSparkBuildsHeatOverSeveralRollsUntilWaterQuenchesIt()
    {
        // Isolate heat release from exhaustion and heat arriving from neighbors.
        var grid = new FireGrid(7, 7, 5);
        int target = grid.ToIndex(3, 3, 2);
        var cells = new ushort[grid.CellCount];
        cells[target] = PackedCell.Pack(15, 0, 2, 0, 1, 0);
        const int pour = 25;
        var fixture = new ShaderSnapshotFixture(1, "spark-to-quenched", 89,
            new ComputeGridDimensions(grid.Width, grid.Height, grid.Depth),
            new ShaderSnapshotLayer(0, 0, cells.Length), cells,
            Parameters: FireSimParameters.Default.WithFuelBurnDown(0, 1),
            ExternalChanges: [
                ShaderSnapshotExternalChanges.Encode(1, new FireSimChange(target, Ignite: true)),
                ShaderSnapshotExternalChanges.Encode(pour, new FireSimChange(target, AddWater: 3))
            ]);

        var capture = Capture(fixture, tickCount: pour);
        ushort current = cells[target];
        foreach (var tick in capture.Ticks.Take(pour - 1))
        {
            int previousHeat = PackedCell.Heat(current);
            foreach (var delta in tick.Deltas)
                if (delta.CellIndex == target) current = delta.NewCell;

            Assert.True(PackedCell.BurningLevel(current) > 0);
            Assert.InRange(PackedCell.Heat(current), Math.Max(3, previousHeat), Math.Max(3, previousHeat) + 2);
        }
        Assert.True(PackedCell.Heat(current) >= 12);
        ushort wet = capture.FinalPackedCells[target];
        Assert.Equal(0, PackedCell.BurningLevel(wet));
        Assert.True(PackedCell.Heat(wet) < 3);
        Assert.True(PackedCell.Water(wet) > 0);
    }

    [UnityShaderFact]
    public void IntenseFireConsumesFuelGraduallyButStillExhaustsUnprotectedMaterial()
    {
        const int width = 8;
        var cells = Enumerable.Repeat(PackedCell.Pack(8, 15, 3, 0, 1, 7), width * width).ToArray();
        var fixture = new ShaderSnapshotFixture(1, "fuel-reaction-window", 89,
            new ComputeGridDimensions(width, width, 1), new ShaderSnapshotLayer(0, 0, cells.Length), cells,
            Parameters: FireSimParameters.Default.WithFuelBurnDown(16, 1));

        var capture = Capture(fixture, tickCount: 16);
        var state = cells.ToArray();
        int elapsed = 0;
        foreach (var tick in capture.Ticks)
        {
            elapsed++;
            foreach (var delta in tick.Deltas)
            {
                int consumed = PackedCell.Fuel(delta.OldCell) - PackedCell.Fuel(delta.NewCell);
                Assert.InRange(consumed, 0, 1);
                state[delta.CellIndex] = delta.NewCell;
            }
            // Even extreme heat and forced burn pressure cannot exhaust eight fuel in two rolls.
            if (elapsed < 8) Assert.All(state, cell => Assert.True(PackedCell.Fuel(cell) > 0));
        }
        Assert.Contains(capture.FinalPackedCells, cell => PackedCell.Fuel(cell) == 0);
        Assert.Equal(capture.FinalPackedCells, state);
    }
}
