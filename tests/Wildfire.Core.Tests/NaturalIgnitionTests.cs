namespace Wildfire.Core.Tests;

public sealed class NaturalIgnitionTests
{
    private static NaturalIgnitionCandidate Dry(int cell) => new(cell, NaturalIgnitionKind.DeadVegetation,
        PackedCell.Pack(8, 0, 3, 0, 1, 0), 0, true);

    [Theory]
    [InlineData(false, 0, 0, 0, SparkCondition.Inactive)]
    [InlineData(true, 0, float.NaN, 0, SparkCondition.UnknownSoil)]
    [InlineData(true, 0, -1, 0, SparkCondition.UnknownSoil)]
    [InlineData(true, 2, 1, 0, SparkCondition.WetFuel)]
    [InlineData(true, 0, .001f, 0, SparkCondition.MoistGround)]
    [InlineData(true, 0, 0, 1, SparkCondition.SpentOrHot)]
    [InlineData(true, 0, 0, 0, SparkCondition.Eligible)]
    public void LocalSparkConditionAndForcedSettlementOpportunityAgree(bool active, int water, float soil,
        int heat, SparkCondition expected)
    {
        foreach (var kind in new[] { NaturalIgnitionKind.FireUsingBuilding, NaturalIgnitionKind.DeadVegetation })
        {
            var source = new NaturalIgnitionCandidate(7, kind, PackedCell.Pack(8, heat, 3, water, 1, 0), soil, active);
            Assert.Equal(expected, source.Condition);
            var opportunity = NaturalIgnition.Evaluate([source], 8, 0, false, NaturalIgnitionParameters.Test);
            Assert.Equal(expected == SparkCondition.Eligible, opportunity.CellIndex.HasValue);
            Assert.Null(NaturalIgnition.Evaluate([source], 7, 0, false, NaturalIgnitionParameters.Test).CellIndex);
        }
    }

    [Fact]
    public void ExistingZeroSeedSavesKeepTheirTemperateSchedule()
    {
        var parameters = NaturalIgnitionParameters.Default;
        var source = Dry(1) with { Kind = NaturalIgnitionKind.FireUsingBuilding };
        for (uint opportunity = 1; opportunity <= 93; opportunity++)
        {
            var decision = NaturalIgnition.Evaluate([source], opportunity * parameters.IntervalTicks, 0, false, parameters);
            Assert.Equal(opportunity == 93, decision.CellIndex.HasValue);
        }
    }

    [Fact]
    public void ConditionalIgnitionHasAnExclusiveCommandWithoutMaterialOverrides()
    {
        var words = FireSimGpuProtocol.EncodeWords([new FireSimChange(31, Ignite: true)], 1);
        Assert.Equal(new uint[] { 31, 8192, 0, 0 }, words);
        Assert.Throws<ArgumentException>(() => FireSimGpuProtocol.EncodeChange(new FireSimChange(31, Ignite: true, AddHeat: 1)));
        Assert.Throws<ArgumentException>(() => FireSimGpuProtocol.EncodeChange(new FireSimChange(31, Ignite: true, SetCell: 0)));
    }

    [Fact]
    public void ReplayAndCandidateOrderPreserveDecision()
    {
        var candidates = Enumerable.Range(0, 64).Select(Dry).ToArray();
        var a = NaturalIgnition.Evaluate(candidates, 480, 314, true, NaturalIgnitionParameters.Test);
        var b = NaturalIgnition.Evaluate(candidates.Reverse().ToArray(), 480, 314, true, NaturalIgnitionParameters.Test);
        Assert.NotNull(a.CellIndex);
        Assert.Equal(a, b);
    }

    [Fact]
    public void SeedAndWeatherInfluenceDeterministicChoice()
    {
        var candidates = Enumerable.Range(0, 64).Select(Dry).ToArray();
        var seeds = Enumerable.Range(0, 32).Select(seed => NaturalIgnition.Evaluate(candidates, 480,
            (uint)seed, false, NaturalIgnitionParameters.Test).CellIndex).Distinct().Count();
        Assert.True(seeds > 1);
        Assert.Contains(Enumerable.Range(0, 32), seed =>
            NaturalIgnition.Evaluate(candidates, 480, (uint)seed, false, NaturalIgnitionParameters.Test).CellIndex !=
            NaturalIgnition.Evaluate(candidates, 480, (uint)seed, true, NaturalIgnitionParameters.Test).CellIndex);
    }

    [Theory]
    [InlineData(0.001f, 0)]
    [InlineData(1f, 0)]
    [InlineData(0f, 1)]
    [InlineData(0f, 3)]
    [InlineData(float.NaN, 0)]
    public void EvenForcedTestOpportunityCannotIgniteWetOrUnknownMoisture(float soil, int water)
    {
        var candidate = Dry(10) with { SoilMoisture = soil, Cell = PackedCell.Pack(8, 0, 3, water, 1, 0) };
        var result = NaturalIgnition.Evaluate([candidate], 8, 0, true, NaturalIgnitionParameters.Test);
        Assert.Null(result.CellIndex);
        Assert.Equal(1, result.Wet);
    }

    [Fact]
    public void InactiveSpentAndAlreadyHotSourcesAreExcluded()
    {
        NaturalIgnitionCandidate[] candidates = [Dry(1) with { Active = false },
            Dry(2) with { Cell = PackedCell.Pack(0, 0, 3, 0, 1, 0) },
            Dry(3) with { Cell = PackedCell.Pack(8, 1, 3, 0, 1, 0) },
            Dry(4) with { Cell = PackedCell.Pack(8, 0, 3, 0, 1, 1) }];
        var result = NaturalIgnition.Evaluate(candidates, 8, 0, true, NaturalIgnitionParameters.Test);
        Assert.Null(result.CellIndex);
        Assert.Equal(1, result.Inactive);
        Assert.Equal(3, result.SpentOrHot);
    }

    [Fact]
    public void MoreCandidatesDoNotMultiplySettlementChance()
    {
        var many = Enumerable.Range(0, 1024).Select(Dry).ToArray();
        var few = new[] { Dry(0) };
        int temperate = 0, drought = 0;
        for (uint opportunity = 1; opportunity <= 4096; opportunity++)
        {
            uint tick = opportunity * NaturalIgnitionParameters.Default.IntervalTicks;
            var a = NaturalIgnition.Evaluate(few, tick, 0, false, NaturalIgnitionParameters.Default);
            var b = NaturalIgnition.Evaluate(many, tick, 0, false, NaturalIgnitionParameters.Default);
            Assert.Equal(a.CellIndex.HasValue, b.CellIndex.HasValue);
            if (a.CellIndex.HasValue) temperate++;
            if (NaturalIgnition.Evaluate(few, tick, 0, true, NaturalIgnitionParameters.Default).CellIndex.HasValue) drought++;
        }
        // A fixed deterministic sample, not a promise about a player's next interval.
        Assert.InRange(temperate, 32, 100);
        Assert.InRange(drought, 180, 340);
    }

    [Fact]
    public void OnlyDueTicksCanStartAnIncident()
    {
        for (uint tick = 0; tick <= 32; tick++)
        {
            var result = NaturalIgnition.Evaluate([Dry(1)], tick, 12, true, NaturalIgnitionParameters.Test);
            Assert.Equal(tick > 0 && tick % 8 == 0, result.CellIndex.HasValue);
        }
        Assert.Equal(480u, NaturalIgnitionParameters.Default.IntervalTicks);
        Assert.Equal(1u, NaturalIgnitionParameters.Default.ChanceOutOf64);
    }
}
