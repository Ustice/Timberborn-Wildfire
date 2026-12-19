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
                if (soil.SoilChanges(field with { Tick = tick++ }, seconds) is { } batch)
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
}
