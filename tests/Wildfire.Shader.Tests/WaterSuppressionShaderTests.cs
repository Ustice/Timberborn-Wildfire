using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class WaterSuppressionShaderTests
{
    [UnityShaderFact]
    public void AFullWaterDoseQuenchesAnIsolatedBurningPineAndPreservesItsFuel()
    {
        // Equivalent lower and upper pine fuel loads from the native containment run.
        // Separate them by more than the two-cell heat exchange radius.
        const int width = 15;
        const int height = 5;
        int dry = 2 + 2 * width, fullWet = 7 + 2 * width, depletedWet = 12 + 2 * width;
        ushort[] cells = new ushort[width * height];
        cells[dry] = cells[fullWet] = BurningPine(8);
        cells[depletedWet] = BurningPine(4);
        var fixture = new ShaderSnapshotFixture(1, "water-quenches-isolated-pine", 89,
            new ComputeGridDimensions(width, height, 1), new ShaderSnapshotLayer(0, 0, 1), cells,
            ExternalChanges: [ShaderSnapshotExternalChanges.Encode(1,
                new FireSimChange(fullWet, AddWater: 3), new FireSimChange(depletedWet, AddWater: 3))]);

        var capture = Capture(fixture, tickCount: 10);
        var first = cells.ToArray();
        foreach (var delta in capture.Ticks[0].Deltas) first[delta.CellIndex] = delta.NewCell;
        Assert.True(PackedCell.BurningLevel(first[dry]) > 0, "The dry control must sustain its fire.");
        Assert.Equal(0, PackedCell.BurningLevel(first[fullWet]));
        Assert.Equal(0, PackedCell.BurningLevel(first[depletedWet]));
        Assert.Equal(8, PackedCell.Fuel(capture.FinalPackedCells[fullWet]));
        Assert.Equal(4, PackedCell.Fuel(capture.FinalPackedCells[depletedWet]));
        Assert.Equal(0, PackedCell.BurningLevel(capture.FinalPackedCells[fullWet]));
        Assert.True(PackedCell.Water(capture.FinalPackedCells[fullWet]) > 0);
    }

    [UnityShaderFact]
    public void StrongSurroundingHeatCanOvercomeAFullWaterDose()
    {
        const int width = 5;
        ushort[] cells = Enumerable.Repeat(
            PackedCell.Pack(fuel: 0, heat: 15, flammability: 0, water: 0, terrain: 0, burningLevel: 0),
            width * width).ToArray();
        const int target = 12;
        cells[target] = BurningPine(8);
        var fixture = new ShaderSnapshotFixture(1, "water-overwhelmed-by-surrounding-heat", 89,
            new ComputeGridDimensions(width, width, 1), new ShaderSnapshotLayer(0, 0, 1), cells,
            ExternalChanges: [ShaderSnapshotExternalChanges.Encode(1, new FireSimChange(target, AddWater: 3))]);

        var capture = Capture(fixture);
        Assert.True(PackedCell.BurningLevel(capture.FinalPackedCells[target]) > 0);
        Assert.True(PackedCell.Water(capture.FinalPackedCells[target]) < 3);
    }

    [UnityShaderFact]
    public void EvaporationUsesHeatBeforeTheLastDampBandCanIgnite()
    {
        // Equal heat on both sides of a wet/dry boundary. The last water band
        // evaporates at exactly the dry ignition threshold for this fuel.
        const int width = 11, dry = 24, damp = 30;
        var cells = Enumerable.Repeat(PackedCell.Pack(0, 2, 0, 0, 0, 0), width * 5).ToArray();
        cells[dry] = PackedCell.Pack(8, 2, 3, 0, 1, 0);
        cells[damp] = PackedCell.Pack(8, 2, 3, 1, 1, 0);
        var fixture = new ShaderSnapshotFixture(1, "last-band-evaporation", 89,
            new ComputeGridDimensions(width, 5, 1), new ShaderSnapshotLayer(0, 0, 1), cells);
        var result = Capture(fixture).FinalPackedCells;
        Assert.True(PackedCell.BurningLevel(result[dry]) > 0);
        Assert.Equal(0, PackedCell.Water(result[damp]));
        Assert.Equal(0, PackedCell.BurningLevel(result[damp]));
        Assert.Equal(1, PackedCell.Heat(result[damp]));
        Assert.Equal(8, PackedCell.Fuel(result[damp]));
    }

    private static ushort BurningPine(int fuel) => PackedCell.Pack(
        fuel: fuel, heat: 8, flammability: 2, water: 0, terrain: 1, burningLevel: 4);
}
