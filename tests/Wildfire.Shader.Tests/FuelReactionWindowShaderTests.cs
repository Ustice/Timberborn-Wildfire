using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class FuelReactionWindowShaderTests
{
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
