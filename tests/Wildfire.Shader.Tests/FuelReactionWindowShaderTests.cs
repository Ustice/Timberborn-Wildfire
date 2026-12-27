using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class FuelReactionWindowShaderTests
{
    [UnityShaderFact]
    public void OnlyFreshDryBrushSpendsItsFirstBandInAFlash()
    {
        // Equal heat across the row isolates local heat release. Turn off
        // random consumption so a spent band can only come from the flash.
        var brush = WildfireMaterialFieldSchema.Default.Lookup(WildfireMaterialClass.Brush);
        var state = WildfireMaterialFieldState.FromMaterialProfile(brush);
        ushort dry = PackedCell.Pack(brush.Fuel, 4, brush.Flammability, 0, brush.Terrain, 0);
        ushort[] row = [dry, PackedCell.SetFuel(dry, 1), dry, PackedCell.SetWater(dry, 1), PackedCell.SetWater(dry, 3)];
        uint vegetation = (state with { MaterialClass = WildfireMaterialClass.Vegetation }).Pack();
        var fixture = new ShaderSnapshotFixture(1, "brush-first-band", 89,
            new ComputeGridDimensions(row.Length, 1, 1), new ShaderSnapshotLayer(0, 0, row.Length), row,
            CompanionFields: [state.Pack(), state.Pack(), vegetation, state.Pack(), state.Pack()],
            Parameters: FireSimParameters.Default.WithFuelBurnDown(0, 1));

        var cells = Capture(fixture).FinalPackedCells;
        Assert.Equal(1, PackedCell.Fuel(cells[0]));
        Assert.InRange(PackedCell.Heat(cells[0]), 12, 14);
        for (int i = 1; i < cells.Length; i++)
        {
            Assert.Equal(PackedCell.Fuel(row[i]), PackedCell.Fuel(cells[i]));
            Assert.True(PackedCell.Heat(cells[i]) <= 6);
        }
        Assert.Equal(0, PackedCell.Water(cells[3]));
        Assert.True(PackedCell.BurningLevel(cells[3]) > 0);
        Assert.Equal(0, PackedCell.BurningLevel(cells[4]));
    }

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
