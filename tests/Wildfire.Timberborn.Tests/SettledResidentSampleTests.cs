using Wildfire.Core;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Core.Tests;

public sealed class SettledResidentSampleTests
{
    [Fact]
    public void ReusingTheSettledLookupDoesNotAllocatePerInspectedCell()
    {
        // Measure only projection and lookup storage. Published classifications
        // and public inspection samples still belong to their callers.
        const int count = 900;
        var readings = new Dictionary<int, VisualFieldReading>(count);
        var parameters = FireSimParameters.Default;
        void Project()
        {
            readings.Clear();
            for (int i = 0; i < count; i++)
                readings.Add(i, TimberbornComputeFireSimulator.ProjectReading((ushort)i, (uint)i, parameters));
        }

        Project();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 8; i++) Project();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(count, readings.Count);
        Assert.True(allocated < count, $"Allocated {allocated} bytes projecting {count * 8} settled cells.");
    }

    [Fact]
    public void NeighborhoodClassifiesCoincidentHazardsBeforeTakingPeaks()
    {
        var resident = new TimberbornBeaverPositionSample("resident", 1, 0, 0);
        // Heavy smoke, a trace of tainted smoke and a burning ash pile.
        // No cell meets either the tainted plume or aftermath condition.
        var samples = new Dictionary<int, TimberbornGpuVisualFieldSample>
        {
            [0] = new(0, 42, 0, .8f, .5f, .9f, AtmosphericSmoke: .7f),
            [1] = new(1, 42, 0, .1f, 0, .2f, SmokeContamination: .3f),
            [2] = new(2, 42, .4f, 0, .6f, .7f, .9f, AshContamination: .2f, Source: true),
        };
        foreach (var sample in samples.Values)
            Assert.Equal(sample, VisualFieldReading.From(sample).At(sample.CellIndex, sample.Tick));

        var exposure = TimberbornBeaverFieldExposureTelemetry.Classify(resident, [0, 1, 2, 3], samples);
        Assert.Equal(4, exposure.CandidateCellCount);
        Assert.Equal(3, exposure.SampledCellCount);
        Assert.Equal(1, exposure.RespiratoryExposureCells);
        Assert.Equal(1, exposure.BurnExposureCells);
        Assert.Equal(1, exposure.ToxicExposureCells);
        Assert.Equal(1, exposure.SteamCells);
        Assert.Equal(0, exposure.ContaminatedSmokeCells);
        Assert.Equal(0, exposure.TaintedAftermathCells);
        Assert.Equal(.8f, exposure.MaxSmoke);
        Assert.Equal(.3f, exposure.MaxSmokeContamination);
        Assert.Equal(.6f, exposure.MaxAsh);
        Assert.Equal(.2f, exposure.MaxAshContamination);
    }

    [Fact]
    public void HotFuelContributesToVisibilityWithoutAddingBreathableSmoke()
    {
        var cell = PackedCell.SetTerrain(PackedCell.SetHeat(PackedCell.SetFuel(0, 12), 2), 1);
        var sample = TimberbornComputeFireSimulator.ProjectReading(cell, 0, FireSimParameters.Default);
        Assert.Equal(.1368f, sample.Visibility, 5);
        Assert.Equal(0, sample.Smoke);
        Assert.Equal(0, sample.AtmosphericSmoke);
        Assert.Equal(0, sample.Fire);
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(2, 1, 0)]
    public void FireAndContaminatedAftermathRemainDistinct(int level, int burn, int aftermath)
    {
        var cell = PackedCell.SetBurningLevel(PackedCell.SetHeat(0, 9), level);
        var air = new WildfireTransportFieldState(2, 3, 4, 3, 5, true);
        var sample = TimberbornComputeFireSimulator.ProjectReading(cell, air.Pack(), FireSimParameters.Default).At(1, 42);
        Assert.Equal(1, sample.CellIndex);
        Assert.Equal(42u, sample.Tick);
        Assert.True(sample.Source);
        Assert.Equal(air.Smoke / 7f, sample.AtmosphericSmoke);
        Assert.Equal(sample.AtmosphericSmoke, sample.Smoke);
        Assert.Equal(level == 0 ? 0f : .78f, sample.Fire, 5);

        var exposure = TimberbornBeaverFieldExposureTelemetry.Classify(new("resident", 1, 0, 0), [1],
            new Dictionary<int, TimberbornGpuVisualFieldSample> { [1] = sample });
        Assert.Equal(1, exposure.RespiratoryExposureCells);
        Assert.Equal(1, exposure.ContaminatedSmokeCells);
        Assert.Equal(1, exposure.ToxicExposureCells);
        Assert.Equal(1, exposure.SteamCells);
        Assert.Equal(burn, exposure.BurnExposureCells);
        Assert.Equal(aftermath, exposure.TaintedAftermathCells);
        Assert.Equal(air.Ash / 7f, exposure.MaxAsh);
        Assert.Equal(air.AshContamination / 7f, exposure.MaxAshContamination);
        Assert.Equal(air.SmokeContamination / 7f, exposure.MaxSmokeContamination);
    }
}
