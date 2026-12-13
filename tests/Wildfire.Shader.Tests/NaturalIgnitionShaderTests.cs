using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class NaturalIgnitionShaderTests
{
    [UnityShaderFact]
    public void HighBitSettlementSeedReachesBothGpuRolls()
    {
        const uint seed = 0x80000001u;
        var parameters = FireSimParameters.Default;
        var cells = Enumerable.Repeat(PackedCell.Pack(8, 0, 0, 0, 1, 0), 64).ToArray();
        var sparks = Enumerable.Range(0, cells.Length).Select(i => new FireSimChange(i, Ignite: true)).ToArray();
        var fixture = new ShaderSnapshotFixture(1, "settlement-seed", seed,
            new ComputeGridDimensions(8, 8, 1), new ShaderSnapshotLayer(0, 0, cells.Length), cells,
            Parameters: parameters, ExternalChanges: [ShaderSnapshotExternalChanges.Encode(1, sparks)]);

        // All cells start cold. With no flammability bonus the conditional spark sets
        // pressure to the ignition point. Default fuel loss uses half pressure rounded up.
        var capture = Capture(fixture);
        var pressure = parameters.IgnitionPoint;
        for (uint i = 0; i < cells.Length; i++)
        {
            uint burn = FireRandom.Hash(i, 1, seed) & 15;
            uint fuel = FireRandom.Hash(i, 1, seed ^ parameters.FireFuelBurnDownRollSeed) & 15;
            bool spent = burn < pressure && fuel < (pressure + 1) / 2;
            Assert.Equal(spent ? 7 : 8, PackedCell.Fuel(capture.FinalPackedCells[i]));
        }
        Assert.Contains(capture.FinalPackedCells, cell => PackedCell.Fuel(cell) == 7);
    }

    [UnityShaderFact]
    public void IsolatedDryMaterialIgnitesButWetSpentAndLaterReplacedInputsDoNot()
    {
        var grid = new FireGrid(25, 5, 3);
        var cells = new ushort[grid.CellCount];
        int[] targets = Enumerable.Range(0, 5).Select(i => grid.ToIndex(i * 5 + 2, 2, 1)).ToArray();
        ushort dry = PackedCell.Pack(2, 0, 1, 0, 1, 0);
        foreach (int cell in targets) cells[cell] = dry;
        cells[targets[1]] = PackedCell.Pack(2, 0, 1, 1, 1, 0);
        cells[targets[2]] = PackedCell.Pack(0, 0, 1, 0, 1, 0);
        FireSimChange[] changes = [new(targets[0], Ignite: true), new(targets[1], Ignite: true),
            new(targets[2], Ignite: true), new(targets[3], Ignite: true), new(targets[3], AddWater: 1),
            new(targets[4], Ignite: true), new(targets[4], SetCell: dry)];
        var fixture = new ShaderSnapshotFixture(1, "conditional-natural-ignition", 0,
            new ComputeGridDimensions(grid.Width, grid.Height, grid.Depth), new ShaderSnapshotLayer(0, 0, cells.Length),
            cells, Parameters: FireSimParameters.Default,
            ExternalChanges: [ShaderSnapshotExternalChanges.Encode(1, changes)]);
        var capture = Capture(fixture);
        Assert.True(PackedCell.BurningLevel(capture.FinalPackedCells[targets[0]]) > 0);
        foreach (int cell in targets.Skip(1)) Assert.Equal(0, PackedCell.BurningLevel(capture.FinalPackedCells[cell]));
        Assert.Equal(1, PackedCell.Water(capture.FinalPackedCells[targets[3]]));
        Assert.All(capture.FinalPackedCells, cell => Assert.InRange(cell, (ushort)0, ushort.MaxValue));
        // No transient request bit may escape as a packed-cell delta or independent mutation.
        Assert.DoesNotContain(capture.Ticks.SelectMany(tick => tick.Deltas), delta => delta.OldCell == delta.NewCell);
    }
}
