using Wildfire.Core;
using Wildfire.Timberborn.Visuals;

namespace Wildfire.Timberborn.Tests;

public sealed class FireVisualActivityTests
{
    [Fact]
    public void EmptyRestoreCanSleepBeforeTheFirstStepButOnlyForThePublishedTick()
    {
        var activity = new FireVisualActivity(0.7f);
        activity.Restore(42, hasEffects: false);
        for (int frame = 0; frame < 710; frame++)
            Assert.False(activity.ShouldRender(42, stationary: false, flash: false, deltaTime: 0));

        Assert.False(activity.ShouldRender(43, true, false, 0));
        Assert.True(activity.ShouldRender(44, false, false, 0));
    }

    [Theory]
    [InlineData(43u, false)]
    [InlineData(null, false)]
    [InlineData(42u, true)]
    public void EmptyRestoreCannotHideAChangeOrFlash(uint? tick, bool flash)
    {
        var activity = new FireVisualActivity(0.7f);
        activity.Restore(42, hasEffects: false);
        Assert.True(activity.ShouldRender(tick, false, flash, 0));
        Assert.True(activity.ShouldRender(42, true, false, 0));
        Fade(activity);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, false)]
    [InlineData(1, 0, 0, 0, true)]
    [InlineData(0, 1, 0, 0, true)]
    [InlineData(0, 0, 1, 0, true)]
    [InlineData(0, 0, 0, 1, true)]
    public void RestoreChecksHiddenLayersAndBothSmokeInputsButIgnoresAshAndVisibility(
        float fire, float seedSmoke, byte targetSmoke, byte steam, bool expected)
    {
        var ash = new WildfireTransportFieldState(steam, targetSmoke, 0, 3, 5, false);
        bool hasEffects = TimberbornGpuIndirectFireRenderer.SeedSmoothedFields(7,
            fields => fields[6] = new(fire, seedSmoke, 1, 1),
            air => air[6] = ash.Pack(), _ => { });
        Assert.Equal(expected, hasEffects);
    }

    [Fact]
    public void EmptyFieldCanSleepButAnUnknownFieldOrIndependentFlashWakesIt()
    {
        var activity = new FireVisualActivity(0.7f);
        Assert.False(activity.ShouldRender(42, true, false, 0));
        Assert.True(activity.ShouldRender(42, false, false, 0));
        Fade(activity);
        Assert.True(activity.ShouldRender(42, true, true, 0));
        Fade(activity);
    }

    [Fact]
    public void RestoredBufferKeepsFadingAcrossPausesStallsAndNewFlashes()
    {
        var activity = new FireVisualActivity(0.7f);
        activity.Restore(42, hasEffects: true);
        for (int i = 0; i < 750; i++)
        {
            Assert.True(activity.ShouldRender(42, true, false, 0));
            Assert.True(activity.ShouldRender(42, true, false, float.NaN));
            Assert.True(activity.ShouldRender(42, true, false, 5));
        }
        Assert.True(activity.ShouldRender(42, true, true, 5));
        Fade(activity);
    }

    private static void Fade(FireVisualActivity activity)
    {
        // 18 / 0.7 seconds at 60 Hz reaches the bound on frame 1543.
        for (int i = 0; i < 1543; i++)
            Assert.True(activity.ShouldRender(42, true, false, 1f / 60f));
        Assert.False(activity.ShouldRender(42, true, false, 1f / 60f));
    }
}
