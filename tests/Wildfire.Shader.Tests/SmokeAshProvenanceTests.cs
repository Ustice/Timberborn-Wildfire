using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class SmokeAshProvenanceTests
{
    [UnityShaderFact]
    public void ToxicSmokeProducesContaminatedAshOnItsLandingSurface()
    {
        ShaderSnapshotCapture capture = Capture(CreateFixture(depth: 1));
        Assert.NotNull(capture.FinalAtmosphericFields);
        WildfireTransportFieldState deposited = WildfireTransportFieldState.Unpack(capture.FinalAtmosphericFields[0]);

        Assert.Equal(1, deposited.Ash);
        Assert.Equal(7, deposited.AshContamination);
    }

    [UnityShaderFact]
    public void AshCreatedFromAirborneToxicSmokeRetainsContaminationWhenFalling()
    {
        ShaderSnapshotCapture capture = Capture(CreateFixture(depth: 2));
        Assert.NotNull(capture.FinalAtmosphericFields);
        WildfireTransportFieldState deposited = WildfireTransportFieldState.Unpack(capture.FinalAtmosphericFields[0]);
        WildfireTransportFieldState airborne = WildfireTransportFieldState.Unpack(capture.FinalAtmosphericFields[1]);

        Assert.Equal(1, deposited.Ash);
        Assert.Equal(7, deposited.AshContamination);
        Assert.Equal(0, airborne.Ash);
    }

    [UnityShaderFact]
    public void OnlyAirborneSmokeAtThresholdDropsNewAshAcrossGroupBoundary()
    {
        // z=3 is the top of one group. The next group starts with thin smoke,
        // dense smoke and burning brush that catches its own ash.
        var grid = new FireGrid(3, 1, 5);
        int floor = grid.ToIndex(0, 0, 3);
        int above = grid.ToIndex(0, 0, 4);
        var cells = new ushort[grid.CellCount];
        var air = new uint[cells.Length];
        var materials = new uint[cells.Length];
        Array.Fill(cells, PackedCell.Pack(0, 0, 0, 0, 1, 0), floor, 3);
        air[above] = new WildfireTransportFieldState(0, 3, 7, 0, 0, false).Pack();
        air[above + 1] = air[above + 2] = new WildfireTransportFieldState(0, 4, 5, 0, 0, false).Pack();
        var brush = WildfireMaterialFieldSchema.Default.Lookup(WildfireMaterialClass.Brush);
        materials[above + 2] = WildfireMaterialFieldState.FromMaterialProfile(brush).Pack();
        cells[above + 2] = PackedCell.Pack(brush.Fuel, 15, brush.Flammability, 0, brush.Terrain, 7);

        var capture = Capture(new ShaderSnapshotFixture(1, "ash-across-groups", 21,
            new ComputeGridDimensions(grid.Width, grid.Height, grid.Depth),
            new ShaderSnapshotLayer(3, floor, grid.Width), cells, air, CompanionFields: materials));
        Assert.NotNull(capture.FinalAtmosphericFields);
        WildfireTransportFieldState At(int index) => WildfireTransportFieldState.Unpack(capture.FinalAtmosphericFields[index]);

        Assert.Equal(0, At(floor).Ash);
        Assert.Equal(1, At(floor + 1).Ash);
        Assert.Equal(5, At(floor + 1).AshContamination);
        Assert.Equal(0, At(floor + 2).Ash);
        Assert.Equal(1, PackedCell.Fuel(capture.FinalPackedCells[above + 2]));
        Assert.Equal(2, At(above + 2).Ash);
    }

    private static ShaderSnapshotFixture CreateFixture(int depth)
    {
        ushort[] cells = new ushort[depth];
        cells[0] = PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 0, terrain: 1, burningLevel: 0);
        uint[] transport = new uint[depth];
        transport[^1] = new WildfireTransportFieldState(
            Steam: 0, Smoke: 7, SmokeContamination: 7, Ash: 0, AshContamination: 0, Source: false).Pack();
        return new ShaderSnapshotFixture(
            FormatVersion: 1,
            Scenario: $"toxic-smoke-ash-provenance-depth{depth}",
            Seed: 21,
            Grid: new ComputeGridDimensions(1, 1, depth),
            SelectedLayer: new ShaderSnapshotLayer(0, 0, 1),
            InitialCells: cells,
            InitialAtmosphericFields: transport);
    }
}
