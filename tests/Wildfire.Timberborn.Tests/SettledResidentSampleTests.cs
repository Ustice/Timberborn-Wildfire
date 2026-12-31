using Wildfire.Core;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Core.Tests;

public sealed class SettledResidentSampleTests
{
    [Fact]
    public void DirectReadMatchesProjectionAcrossEveryPackedCellAndTransportBand()
    {
        var parameters = FireSimParameters.Default with { VisualFireHeatWeight = .27f };
        var cells = new ushort[ushort.MaxValue + 1];
        var transport = new uint[cells.Length];
        for (int i = 0; i < cells.Length; i++) cells[i] = (ushort)i;
        var field = new SettledResidentField(cells, transport, parameters);
        var clear = new ResidentSamples();
        var filled = new ResidentSamples();
        Assert.True(field.Available);
        Assert.False(default(SettledResidentField).Available);
        for (int i = 0; i < cells.Length; i++)
            Assert.Equal(TimberbornComputeFireSimulator.ProjectReading(cells[i], 0, parameters), clear.ReadSettled(field, i));

        for (int i = 0; i < cells.Length; i++) transport[i] = (uint)i;
        var next = new SettledResidentField(cells, transport, parameters);
        for (int i = 0; i < cells.Length; i++)
            Assert.Equal(TimberbornComputeFireSimulator.ProjectReading(cells[i], transport[i], parameters), filled.ReadSettled(next, i));
    }

    [Fact]
    public void OverlappingNeighborhoodsMatchSurfaceInspectionWithoutLosingQuietCells()
    {
        var grid = new FireGrid(6, 4, 2);
        var cells = new ushort[grid.CellCount];
        var transport = new uint[grid.CellCount];
        cells[0] = PackedCell.SetBurningLevel(0, 1);
        transport[1] = new WildfireTransportFieldState(1, 5, 4, 3, 5, true).Pack();
        var parameters = FireSimParameters.Default;
        var samples = new ResidentSamples();
        var positions = Enumerable.Range(0, 512)
            .Select(i => new TimberbornBeaverPositionSample($"b{i}", i % 3, 0, i % 2)).ToArray();
        samples.Collect(grid, TimberbornBeaverPositionSnapshot.Available(positions));
        var field = new SettledResidentField(cells, transport, parameters);
        var direct = samples.Snapshot(field);
        // The two active cells are shared across hundreds of footprints.
        Assert.Equal(field.Project(0), samples.Samples[0]);
        Assert.Equal(field.Project(1), samples.Samples[1]);
        samples.Samples.Clear();
        foreach (int i in samples.DistinctCells())
            samples.Samples[i] = TimberbornComputeFireSimulator.ProjectReading(cells[i], transport[i], parameters);
        var surface = samples.Snapshot();
        samples.Clear();

        Assert.Equal(512, direct.SampledBeavers);
        Assert.Equal(0, direct.SkippedBoundedSampling);
        Assert.Equal(surface.Classifications, direct.Classifications);
        Assert.All(direct.Classifications, row => Assert.Equal(row.CandidateCellCount, row.SampledCellCount));
        Assert.True(direct.Classifications[0].HasExposure);
        Assert.False(direct.Classifications[1].HasExposure);
    }

    [Fact]
    public void NextSurveyReadsTheNewPlumeWithoutChangingThePublishedDose()
    {
        var samples = new ResidentSamples();
        var grid = new FireGrid(1, 1, 1);
        var positions = TimberbornBeaverPositionSnapshot.Available([new("b", 0, 0, 0)]);
        ushort[] cells = [0];
        uint[] transport = [new WildfireTransportFieldState(0, 7, 4, 0, 0, false).Pack()];
        samples.Collect(grid, positions);
        var first = samples.Snapshot(new SettledResidentField(cells, transport, FireSimParameters.Default));
        samples.Clear();
        transport[0] = new WildfireTransportFieldState(6, 0, 0, 0, 0, false).Pack();
        samples.Collect(grid, positions);
        var next = samples.Snapshot(new SettledResidentField(cells, transport, FireSimParameters.Default));
        Assert.Equal(1, first.ContaminatedSmokeCells);
        Assert.Equal(0, first.SteamCells);
        Assert.Equal(0, next.ContaminatedSmokeCells);
        Assert.Equal(1, next.SteamCells);
    }

    [Fact]
    public void DirectProjectionDoesNotAllocatePerInspectedCell()
    {
        var cells = new ushort[900];
        var transport = new uint[cells.Length];
        for (int i = 0; i < cells.Length; i++) transport[i] = (uint)i;
        var field = new SettledResidentField(cells, transport, FireSimParameters.Default);
        var samples = new ResidentSamples();
        for (int i = 0; i < cells.Length; i++) samples.ReadSettled(field, i);
        float observed = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 8; i++)
        {
            samples.Clear();
            for (int j = 0; j < cells.Length; j++) observed += samples.ReadSettled(field, j).Smoke;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(observed > 0);
        Assert.True(allocated < cells.Length, $"Allocated {allocated} bytes projecting {cells.Length * 8} settled cells.");
    }

    [Fact]
    public void QuietReadingsStillCountAndIsolatedTracesStillSetPeaks()
    {
        var samples = new Dictionary<int, TimberbornGpuVisualFieldSample>
        {
            [0] = new(0, 1, 0, 0, 0, 0),
            [1] = new(1, 1, .01f, 0, 0, 0),
            [2] = new(2, 1, 0, .02f, 0, 0),
            [3] = new(3, 1, 0, 0, .03f, 0),
            [4] = new(4, 1, 0, 0, 0, 0, Steam: .04f),
            [5] = new(5, 1, 0, 0, 0, 0, SmokeContamination: .05f),
            [6] = new(6, 1, 0, 0, 0, 0, AshContamination: .06f),
            [7] = new(7, 1, 0, 0, 0, 0),
        };
        var result = TimberbornBeaverFieldExposureTelemetry.Classify(
            new("resident", 1, 1, 0), [0, 1, 2, 3, 4, 5, 6, 7, 8], samples);

        Assert.Equal(9, result.CandidateCellCount);
        Assert.Equal(8, result.SampledCellCount);
        Assert.False(result.HasExposure);
        Assert.Equal((.01f, .02f, .03f, .04f, .05f, .06f),
            (result.MaxFire, result.MaxSmoke, result.MaxAsh, result.MaxSteam,
                result.MaxSmokeContamination, result.MaxAshContamination));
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
