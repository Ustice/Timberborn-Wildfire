using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class SoilExchangeTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void BadtideAndRecoveryFollowExactTerracesAcrossEverySlice(int seconds)
    {
        var grid = new FireGrid(1, 1, 6);
        TimberbornInitialEnvironmentCapture Soil(float level) => new(grid, [0, 3],
            [new(1, 0, 0, false, false), new(4, 12, level, true, level > 0)], []);
        var field = new FireSimSnapshot(1, grid, 0, FireSimParameters.Default, 0,
            new ushort[6], new uint[6], new uint[6], new uint[6], new uint[6], new(0, [], []), []);
        uint tick = 101;
        List<FireSimSoilChange> Cycle(float level)
        {
            var soil = Soil(level);
            List<FireSimSoilChange> changes = [];
            for (int i = 0; i < PassiveDrying.Interval; i += seconds)
                if (soil.SoilChanges(field with { Tick = tick++ }, new([]), seconds) is { } batch)
                    changes.AddRange(batch);
            return changes;
        }
        Assert.Empty(Cycle(0));
        Assert.Equal(new FireSimSoilChange(4, 4), Assert.Single(Cycle(0.45f)));
        field.CompanionFields[4] = 4u << 25;
        Assert.Empty(Cycle(0.45f));
        Assert.Equal(new FireSimSoilChange(4, 7), Assert.Single(Cycle(1)));
        Assert.Equal(new FireSimSoilChange(4, 0), Assert.Single(Cycle(0)));
        field.CompanionFields[5] = 7u << 25;
        Assert.Equal(new FireSimSoilChange(5, 0), Assert.Single(Cycle(0.45f)));
    }

    [Fact]
    public void OnlyLooseFertileAshOnTheContaminatedSurfaceChangesGrade()
    {
        var grid = new FireGrid(8, 1, 4);
        var samples = Enumerable.Range(8, 8).Select(i =>
            new TimberbornSurfaceSoilSample(i, 0, i == 8 ? 0 : .44f, false, i != 8));
        var bank = new TimberbornInitialEnvironmentCapture(grid, Enumerable.Range(0, 8), samples,
            [new TimberbornWaterColumnSample(2, 0, 1, 4, .4f, .72f, 0)]);
        var field = Empty(grid) with { PendingChanges = [new(11, SetAsh: 0)] };
        var pile = WildfireTransportFieldState.Empty with { Ash = 2 };
        Array.Fill(field.TransportFields, pile.Pack());
        field.TransportFields[12] = (pile with { Source = true }).Pack();
        field.TransportFields[13] = (pile with { AshContamination = 1 }).Pack();
        field.TransportFields[14] = 0;
        // A new deposit on already contaminated soil still needs an exposure.
        field.CompanionFields[15] = 4u << 25;
        var inputs = new EnvironmentInputs([9]);
        Sweep(bank, field, inputs);
        Assert.Equal(new FireSimChange(15, SetAshContamination: 4), Assert.Single(inputs.Changes));
    }

    [Fact]
    public void AThinUpperFilmDefersTaintWithoutProtectingTheBankBelow()
    {
        var grid = new FireGrid(2, 1, 6);
        List<TimberbornSurfaceSoilSample> soil = [
            new(8, 0, .44f, false, true),
            new(3, 8, 0, true, false),
            new(2, 12, float.Epsilon, true, true)];
        List<TimberbornWaterColumnSample> water = [
            new(0, 0, 1, 3, 0, .5f, 3),
            new(0, 0, 4, 6, float.Epsilon, 0, 0)];
        var before = new TimberbornInitialEnvironmentCapture(grid, [0, 1, 6], soil, water);
        var field = Empty(grid);
        var pile = (WildfireTransportFieldState.Empty with { Ash = 1 }).Pack();
        field.TransportFields[2] = field.TransportFields[8] = pile;
        var lower = new EnvironmentInputs([]);
        Sweep(before, field, lower);
        Assert.Equal(new FireSimChange(2, SetAshContamination: 1), Assert.Single(lower.Changes));

        water[0] = water[0] with { Depth = 5 };
        water[1] = water[1] with { Depth = -0f, Overflow = 1 };
        var after = before.RefreshFields(soil, water);
        Assert.True(after.SharesWaterGeometry(before));
        Assert.True(after.SharesSoilGeometry(before));
        var upper = new EnvironmentInputs([]);
        Sweep(after, field, upper);
        Assert.Equal(new FireSimChange(8, SetAshContamination: 4), Assert.Single(upper.Changes));
        Assert.False(before.HasLiquidAt(2));
        Assert.True(before.HasLiquidAt(8));
    }

    [Fact]
    public void LargeTerraceMakesProgressWithoutRegradingOrDuplicatingPiles()
    {
        var grid = new FireGrid(128, 128, 2);
        const int area = 128 * 128;
        var bank = new TimberbornInitialEnvironmentCapture(grid, Enumerable.Range(0, area),
            Enumerable.Range(area, area).Select(i => new TimberbornSurfaceSoilSample(i, 0, .44f, false, true)), []);
        var field = Empty(grid);
        var pile = WildfireTransportFieldState.Empty with { Ash = 3 };
        Array.Fill(field.TransportFields, pile.Pack(), area, area);
        int remaining = area;
        for (int pass = 0; remaining > 0; pass++)
        {
            var inputs = new EnvironmentInputs([]);
            Sweep(bank, field, inputs);
            Assert.InRange(inputs.Changes.Count, 1, remaining);
            if (pass == 0) Assert.True(inputs.Changes.Count < remaining);
            foreach (var edit in inputs.Changes)
            {
                Assert.Null(edit.SetAsh);
                Assert.Equal(pile.Pack(), field.TransportFields[edit.CellIndex]);
                field.TransportFields[edit.CellIndex] = (pile with { AshContamination = edit.SetAshContamination!.Value }).Pack();
            }
            remaining -= inputs.Changes.Count;
        }
        var done = new EnvironmentInputs([]);
        Sweep(bank, field, done);
        Assert.Empty(done.Changes);
    }

    private static FireSimSnapshot Empty(FireGrid grid) =>
        new(1, grid, 0, FireSimParameters.Default, 0, new ushort[grid.CellCount], new uint[grid.CellCount],
            new uint[grid.CellCount], new uint[grid.CellCount], new uint[grid.CellCount], new(0, [], []), []);

    private static void Sweep(TimberbornInitialEnvironmentCapture bank, FireSimSnapshot field, EnvironmentInputs inputs)
    {
        for (uint tick = 0; tick < PassiveDrying.Interval; tick++)
            bank.SoilChanges(field with { Tick = tick }, inputs, 1);
    }
}
