using Wildfire.Core;
using Wildfire.Timberborn.Visuals;

namespace Wildfire.Timberborn.Tests;

public sealed class FireVisualActivityTests
{
    [Fact]
    public void EmptyRestoreCanSleepBeforeTheFirstStepButOnlyForThePublishedTick()
    {
        var activity = new FireVisualActivity();
        activity.Restore(42, hasEffects: false);
        for (int frame = 0; frame < 710; frame++)
            Assert.Null(activity.SmoothingDelta(42, stationary: false, flash: false, deltaTime: 0));

        Assert.Null(activity.SmoothingDelta(43, true, false, 0));
        Assert.NotNull(activity.SmoothingDelta(44, false, false, 0));
    }

    [Theory]
    [InlineData(43u, false)]
    [InlineData(null, false)]
    [InlineData(42u, true)]
    public void EmptyRestoreCannotHideAChangeOrFlash(uint? tick, bool flash)
    {
        var activity = new FireVisualActivity();
        activity.Restore(42, hasEffects: false);
        Assert.NotNull(activity.SmoothingDelta(tick, false, flash, 0));
        Assert.NotNull(activity.SmoothingDelta(42, true, false, 0));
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
        var activity = new FireVisualActivity();
        Assert.Null(activity.SmoothingDelta(42, true, false, 0));
        Assert.NotNull(activity.SmoothingDelta(42, false, false, 0));
        Fade(activity);
        Assert.NotNull(activity.SmoothingDelta(42, true, true, 0));
        Fade(activity);
    }

    [Fact]
    public void RestoredBufferKeepsFadingAcrossPausesStallsAndNewFlashes()
    {
        var activity = new FireVisualActivity();
        activity.Restore(42, hasEffects: true);
        for (int i = 0; i < 260; i++)
        {
            Assert.NotNull(activity.SmoothingDelta(42, true, false, 0));
            Assert.NotNull(activity.SmoothingDelta(42, true, false, float.NaN));
            Assert.NotNull(activity.SmoothingDelta(42, true, false, 5));
        }
        Assert.NotNull(activity.SmoothingDelta(42, true, true, 5));
        Fade(activity);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void LastPassClearsOnlyInvisibleCloudsAndLeavesFlameBelowItsOldBound(int hz)
    {
        var activity = new FireVisualActivity();
        activity.Restore(42, hasEffects: true);
        float dt = 1f / hz;
        double cloud = 1, fire = 1;
        int frames = 0;
        while (activity.SmoothingDelta(42, true, false, dt) is float elapsed)
        {
            Assert.True(++frames <= 10 * Math.Max(30, hz));
            if (elapsed != dt) Assert.True(cloud * 1.35 < .015);
            cloud *= 1 - Math.Min(1, elapsed * FireEffectTuning.SlowestDecay);
            fire *= Math.Exp(-FireEffectTuning.FireDownSpeed * Math.Min(elapsed, 1f / 30));
        }
        Assert.Equal(0, cloud);
        Assert.True(fire < 2e-8);
        Assert.Equal(dt, activity.SmoothingDelta(43, false, false, dt));
    }

    private static void Fade(FireVisualActivity activity)
    {
        for (int i = 0; i < 539; i++)
            Assert.Equal(1f / 60f, activity.SmoothingDelta(42, true, false, 1f / 60f));
        Assert.Equal(0f, activity.SmoothingDelta(42, true, false, 0));
        Assert.True(activity.SmoothingDelta(42, true, false, 1f / 60f) > 1);
        Assert.Null(activity.SmoothingDelta(42, true, false, 1f / 60f));
    }
}
