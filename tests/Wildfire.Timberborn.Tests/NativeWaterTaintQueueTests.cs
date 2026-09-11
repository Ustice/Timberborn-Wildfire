namespace Wildfire.Timberborn.Tests;

// Executed native counterexamples for proposed ash contamination through paired fluid requests.
public sealed class NativeWaterTaintQueueTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PairedGradeRequestsCanCreateNetWaterWhenCleanRemovalClips(bool addFirst)
    {
        using var f = new NativeWaterRemovalTaskFixture(depth: .1f);
        if (addFirst) f.Add(.2f, dirty: true);
        f.Remove(.2f);
        if (!addFirst) f.Add(.2f, dirty: true);
        var receipt = f.Complete();
        Assert.InRange(receipt.Clean, .09999f, .10001f);
        Assert.InRange(f.Depth + f.Overflow, .19999f, .20001f);
        Assert.InRange(f.Contamination, .99999f, 1f);
    }

    [Fact]
    public void ZeroVolumeDirtyRequestCannotRepresentDissolvedAsh()
    {
        using var f = new NativeWaterRemovalTaskFixture();
        f.Add(0, dirty: true);
        Assert.Equal((0f, 0f), f.Complete());
        Assert.Equal(1, f.Depth);
        Assert.Equal(0, f.Contamination);
    }
}
