using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BucketPinLayoutTests
{
    [Fact]
    public void OverlappingVolunteersRemainDistinctAndCenteredOnTheirSharedPosition()
    {
        BucketPinLayout[] pins = [new(200, 60, false), new(200, 60, true), new(200, 60, false)];
        Span<float> centers = stackalloc float[3];
        BucketPinLayout.Spread(pins, centers);
        Assert.Equal(200, centers[1]);
        Assert.Equal(200 - BucketPinLayout.Spacing, centers[0]);
        Assert.Equal(200 + BucketPinLayout.Spacing, centers[2]);
        Assert.True(pins[1].Full);
    }

    [Fact]
    public void CrossingWorkersKeepTheirOwnWaterAndLeaveDistantWorkersAlone()
    {
        BucketPinLayout[] pins = [new(110, 40, false), new(104, 120, true), new(100, 30, true)];
        Span<float> centers = stackalloc float[3];
        BucketPinLayout.Spread(pins, centers);
        Assert.Equal(104, centers[1]);
        Assert.True(pins[0].Full);
        Assert.False(pins[2].Full);
        Assert.Equal(105, (centers[0] + centers[2]) / 2);
        var dx = centers[2] - centers[0];
        Assert.Equal(BucketPinLayout.Spacing, MathF.Sqrt(dx * dx + 100), precision: 3);
    }
}
