using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class ColdGroupShaderTests
{
    [UnityShaderFact]
    public void PartialGroupsCarryEditsAndMatchFullSolverAcrossHeatSmokeAndAshBoundaries()
    {
        // End all three dimensions inside a group. Smoke at x=6 drifts two
        // cells into the next group. A second fire starts in a cold corner.
        var grid = new FireGrid(35, 26, 11);
        var cells = new ushort[grid.CellCount];
        var air = new uint[cells.Length];
        int wet = grid.ToIndex(0, 25, 0);
        int spark = grid.ToIndex(34, 25, 10);
        cells[spark] = PackedCell.Pack(15, 0, 3, 0, 1, 0);
        cells[grid.ToIndex(16, 8, 4)] = PackedCell.Pack(15, 15, 2, 0, 1, 7);
        air[grid.ToIndex(6, 3, 3)] = new WildfireTransportFieldState(0, 7, 6, 0, 0, false).Pack();
        air[grid.ToIndex(23, 14, 8)] = new WildfireTransportFieldState(7, 0, 0, 3, 5, false).Pack();
        var fixture = new ShaderSnapshotFixture(1, "partial-cold-groups", 89,
            new ComputeGridDimensions(grid.Width, grid.Height, grid.Depth),
            new ShaderSnapshotLayer(0, 0, grid.Width * grid.Height), cells, air,
            Wind: new FireSimWind(1, 0, 1),
            ExternalChanges: [
                ShaderSnapshotExternalChanges.Encode(1, new FireSimChange(wet, SetWater: 2)),
                ShaderSnapshotExternalChanges.Encode(3, new FireSimChange(spark, Ignite: true))
            ]);

        const int steps = 6;
        var reference = FullGrid(fixture, steps);
        var actual = Capture(fixture, steps);
        Assert.Equal(2, PackedCell.Water(actual.FinalPackedCells[wet]));
        Assert.Contains(actual.Ticks[2].Deltas, d => d.CellIndex == spark && PackedCell.BurningLevel(d.NewCell) > 0);
        Assert.Equal(reference.FinalPackedCells, actual.FinalPackedCells);
        Assert.NotNull(actual.FinalAtmosphericFields);
        Assert.Equal(reference.FinalAtmosphericFields, actual.FinalAtmosphericFields);
        Assert.NotNull(actual.Visual?.Checksum);
        Assert.Equal(reference.Visual?.Checksum, actual.Visual.Checksum);
        // Parallel append order is unspecified.
        static IEnumerable<ShaderSnapshotDelta> Ordered(ShaderSnapshotTick tick) =>
            tick.Deltas.OrderBy(d => (d.CellIndex, d.OldCell, d.NewCell));
        for (int i = 0; i < steps; i++)
            Assert.Equal(Ordered(reference.Ticks[i]), Ordered(actual.Ticks[i]));
    }

    private static ShaderSnapshotCapture FullGrid(ShaderSnapshotFixture fixture, int steps)
    {
        string shader = File.ReadAllText(Path.Combine(FindRepoRoot(), "src/Wildfire.Unity/FireSim.compute"));
        var folder = Directory.CreateTempSubdirectory("wildfire-reference-");
        try
        {
            string file = Path.Combine(folder.FullName, "FireSim.compute");
            File.WriteAllText(file, "#define WILDFIRE_REFERENCE_GRID 1\n" + shader);
            return Capture(fixture, steps, file);
        }
        finally { folder.Delete(recursive: true); }
    }
}
