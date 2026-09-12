namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshSoilSourceTests
{
    [Fact]
    public void NativeTasksGrowPublishSpreadAndDecayAfterSourceRemoval()
    {
        var f = new NativeAshSoilSourceFixture();
        f.Step((6, .9f));
        Assert.Equal(.2f, f.Candidates[6]); Assert.Equal(.1f, f.Levels[6]); Assert.True(f.Changed[6]);
        for (int i = 0; i < 8; i++) f.Step((6, .9f));
        Assert.Equal(.9f, f.Candidates[6]); Assert.True(f.Levels[7] > 0);
        float peak = f.Levels[6];
        for (int i = 0; i < 30; i++) f.Step();
        Assert.True(peak > 0); Assert.All(f.Levels, level => Assert.Equal(0, level));
        Assert.All(f.Candidates, candidate => Assert.Equal(0, candidate));
    }

    [Fact]
    public void StrongerNativeCandidateIsRetainedAndSourceDoesNotJumpTerrainLayers()
    {
        var f = new NativeAshSoilSourceFixture();
        f.Candidates[6] = .9f; f.Levels[6] = .9f;
        f.Step((6, .3f));
        Assert.Equal(.85f, f.Candidates[6], 6); Assert.True(f.Levels[6] > .3f);
        Assert.Equal(0, f.Candidates[21]); Assert.Equal(0, f.Levels[21]);
        f.Step((21, .6f));
        Assert.True(f.Candidates[21] > 0); Assert.True(f.Levels[21] > 0);
    }
}
