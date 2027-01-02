using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Visuals;

namespace Wildfire.Timberborn.Tests;

public sealed class KindlingTests
{
    [Fact]
    public void PlumeBuildsBeforeTheEmberAppears()
    {
        var steps = Enumerable.Range(0, 5).Reverse().Select(n => new KindlingCue(4, n)).ToArray();
        Assert.Equal(steps[0].Density, steps[1].Density);
        for (int i = 2; i < steps.Length; ++i) Assert.True(steps[i].Density > steps[i - 1].Density);
        Assert.All(steps[..4], s => Assert.False(s.Glowing));
        Assert.True(steps[^1].Glowing);
    }

    [Fact]
    public void OnlyTheNearestAudibleEmberGetsTheQuietCrackle()
    {
        var grid = new FireGrid(100, 10, 4);
        var origin = new Vector3(.5f, .25f, .5f);
        KindlingCue distant = new(grid.ToIndex(40,0,0), 0);
        KindlingCue early = new(grid.ToIndex(1,0,0), 1);
        KindlingCue low = new(grid.ToIndex(3,1,0), 0);
        KindlingCue high = new(grid.ToIndex(1,1,2), 0);
        Assert.Null(KindlingCue.NearestGlow([early, distant], grid, origin));
        Assert.Equal(new Vector3(1.5f, 2.25f, 1.5f),
            KindlingCue.NearestGlow([early, distant, low, high], grid, origin));
    }

    [Fact]
    public void OnlyConfirmedSparksBridgeIntoTheFlameAndNeverExtendAudio()
    {
        var cues = new KindlingPresentation();
        cues.Commit([new(1, 0), new(2, 0), new(3, 0)], [], []);
        Assert.True(cues.Visible);
        ushort lit = PackedCell.Pack(8, 2, 3, 0, 1, 4);
        cues.Commit([], [1, 2], [new(1, 0, lit), new(2, 0, 0), new(3, 0, lit)]);
        Assert.Empty(cues.Active);
        Assert.Equal(1, Assert.Single(cues.Trails).Cue.Cell);
        cues.Advance(.4f);
        Assert.True(cues.Visible);
        cues.Advance(1.1f);
        Assert.False(cues.Visible);
    }
}
