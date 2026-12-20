using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BucketPinLayoutTests
{
    [Fact]
    public void AFullCrewAndThreeIndependentReturnsFitAtOneEntrance()
    {
        var pins = Enumerable.Range(0, 6).Select(i => new BucketPinLayout(0, 100, i >= 3)).ToArray();
        var centers = new float[pins.Length];
        Assert.True(BucketPinLayout.TrySpread(pins, centers, 800));
        Assert.Equal(new float[] { 16, 53, 90, 127, 164, 201 }, centers);
        Assert.Equal(new[] { false, false, false, true, true, true }, pins.Select(p => p.Full));
    }

    [Fact]
    public void OverlappingVolunteersRemainDistinctAndCenteredOnTheirSharedPosition()
    {
        BucketPinLayout[] pins = [new(200, 60, false), new(200, 60, true), new(200, 60, false)];
        Span<float> centers = stackalloc float[3];
        Assert.True(BucketPinLayout.TrySpread(pins, centers, 800));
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
        Assert.True(BucketPinLayout.TrySpread(pins, centers, 800));
        Assert.Equal(104, centers[1]);
        Assert.True(pins[0].Full);
        Assert.False(pins[2].Full);
        Assert.Equal(105, (centers[0] + centers[2]) / 2);
        var dx = centers[2] - centers[0];
        Assert.Equal(BucketPinLayout.Spacing, MathF.Sqrt(dx * dx + 100), precision: 3);
    }

    [Theory]
    [InlineData(2, 16, 53, 90)]
    [InlineData(798, 710, 747, 784)]
    public void AGroupAtEitherSideKeepsEveryPailInsideTheViewport(float x, float first, float middle, float last)
    {
        BucketPinLayout[] pins = [new(x, 70, false), new(x, 70, true), new(x, 70, false)];
        var centers = new float[3];
        Assert.True(BucketPinLayout.TrySpread(pins, centers, 800));
        Assert.Equal(new[] { first, middle, last }, centers);
        Assert.True(pins[1].Full);
    }

    [Fact]
    public void ASeparatedWorkerStaysInPlaceWhenTheOtherTwoReachTheLeftEdge()
    {
        BucketPinLayout[] pins = [new(1, 120, true), new(2, 120, false), new(20, 220, true)];
        var centers = new float[3];
        Assert.True(BucketPinLayout.TrySpread(pins, centers, 800));
        Assert.Equal(new float[] { 16, 53, 20 }, centers);
    }

    [Fact]
    public void SelectedBucketWaitsForLayoutThenFitsAtTheRightEdge()
    {
        BucketPinLayout[] pins = [new(800, 50, true)];
        var centers = new float[1];
        Assert.False(BucketPinLayout.TrySpread(pins, centers, float.NaN));
        Assert.False(BucketPinLayout.TrySpread(pins, centers, 0));
        Assert.True(BucketPinLayout.TrySpread(pins, centers, 800));
        Assert.Equal(784, centers[0]);
    }
}
