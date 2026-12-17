using Wildfire.Timberborn.Visuals;

namespace Wildfire.Timberborn.Tests;

public sealed class FireVisualActivityTests
{
    [Fact]
    public void EmptyFieldCanSleepButAnUnknownFieldOrIndependentFlashWakesIt()
    {
        var activity = new FireVisualActivity(0.7f);
        Assert.False(activity.ShouldRender(true, false, 0));
        Assert.True(activity.ShouldRender(false, false, 0));
        Fade(activity);
        Assert.True(activity.ShouldRender(true, true, 0));
        Fade(activity);
    }

    [Fact]
    public void RestoredBufferKeepsFadingAcrossPausesStallsAndNewFlashes()
    {
        var activity = new FireVisualActivity(0.7f);
        activity.MarkActive();
        for (int i = 0; i < 750; i++)
        {
            Assert.True(activity.ShouldRender(true, false, 0));
            Assert.True(activity.ShouldRender(true, false, float.NaN));
            Assert.True(activity.ShouldRender(true, false, 5));
        }
        Assert.True(activity.ShouldRender(true, true, 5));
        Fade(activity);
    }

    private static void Fade(FireVisualActivity activity)
    {
        // 18 / 0.7 seconds at 60 Hz reaches the bound on frame 1543.
        for (int i = 0; i < 1543; i++)
            Assert.True(activity.ShouldRender(true, false, 1f / 60f));
        Assert.False(activity.ShouldRender(true, false, 1f / 60f));
    }
}
