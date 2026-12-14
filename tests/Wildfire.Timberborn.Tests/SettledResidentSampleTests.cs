using Wildfire.Core;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Core.Tests;

public sealed class SettledResidentSampleTests
{
    [Fact]
    public void HotFuelContributesToVisibilityWithoutAddingBreathableSmoke()
    {
        var cell = PackedCell.SetTerrain(PackedCell.SetHeat(PackedCell.SetFuel(0, 12), 2), 1);
        var sample = TimberbornComputeFireSimulator.ProjectSample(1, 42, cell, 0, FireSimParameters.Default);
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
        var sample = TimberbornComputeFireSimulator.ProjectSample(1, 42, cell, air.Pack(), FireSimParameters.Default);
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
