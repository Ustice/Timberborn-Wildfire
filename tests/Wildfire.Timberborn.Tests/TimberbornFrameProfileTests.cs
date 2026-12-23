using Wildfire.Timberborn.Qa;
using Xunit;

namespace Wildfire.Timberborn.Tests;

public sealed class TimberbornFrameProfileTests
{
    [Fact]
    public void CorrelatesCompletedCollectionsWithIntervalsAndResetsBetweenCaptures()
    {
        var profile = new TimberbornFrameProfile();
        profile.Execute("qa-frame-profile start 5");
        profile.Sample(2000, 40); // Earlier collections are outside the sample.
        for (int i = 1; i <= 79; i++) profile.Sample(2000 + i * .0625, 40);
        profile.Sample(2005.1875, 42);
        string result = profile.Execute("qa-frame-profile status");
        Assert.Contains("gc_collections=2 frames_with_gc=1 worst_with_gc_ms=250.000000 worst_without_gc_ms=62.500000", result);
        profile.Sample(3000, 100);
        Assert.Equal(result, profile.Execute("qa-frame-profile status"));
        profile.Execute("qa-frame-profile start 5");
        profile.Sample(4000, 100);
        for (int i = 1; i <= 80; i++) profile.Sample(4000 + i * .0625, 100);
        Assert.Contains("gc_collections=0 frames_with_gc=0 worst_with_gc_ms=0.000000 worst_without_gc_ms=62.500000",
            profile.Execute("qa-frame-profile status"));
    }

    [Fact]
    public void CapturesCompleteIntervalsIncludingHitchesAndStopsWithoutFurtherSamples()
    {
        var profile = new TimberbornFrameProfile();
        profile.Sample(1000); // Idle time must not leak into the measurement.
        profile.Execute("qa-frame-profile start 5");
        profile.Sample(2000); // First boundary discards the partial starting frame.
        for (int i = 1; i <= 79; i++) profile.Sample(2000 + i * .0625);
        Assert.Contains("profile_state=capturing", profile.Execute("qa-frame-profile status"));
        profile.Sample(2005.1875);
        string result = profile.Execute("qa-frame-profile status");
        Assert.Contains("profile_state=completed", result);
        Assert.Contains("samples=80 elapsed_seconds=5.187500", result);
        Assert.Contains("p50_ms=62.500000 p95_ms=62.500000 p99_ms=250.000000 worst_ms=250.000000", result);
        Assert.Contains("over_33ms=80 over_50ms=80 over_100ms=1", result);
        profile.Sample(3000);
        Assert.Equal(result, profile.Execute("qa-frame-profile status"));
        profile.Clear();
        Assert.Contains("profile_state=idle", profile.Execute("qa-frame-profile status"));
        Assert.Contains("samples=0", profile.Execute("qa-frame-profile status"));
    }

    [Fact]
    public void MixedFrameLengthsUseOnlyCapturedSamplesAndStrictHitchThresholds()
    {
        var profile = new TimberbornFrameProfile();
        profile.Execute("qa-frame-profile start 5");
        // The first 50 ms interval is exactly on a threshold. Later intervals
        // arrive out of order by length, including one frame over 100 ms.
        foreach (double boundary in new[] { 0, .05, .125, .15625, .21875, 5.0 })
            profile.Sample(boundary, 1);

        string status = profile.Execute("qa-frame-profile status");
        Assert.Contains("samples=5 elapsed_seconds=5.000000", status);
        Assert.Contains("p50_ms=62.500000 p95_ms=4781.250000 p99_ms=4781.250000", status);
        Assert.Contains("over_33ms=4 over_50ms=3 over_100ms=1", status);
        Assert.Equal(status, profile.Execute("qa-frame-profile status"));
    }

    [Fact]
    public void CapacityFailureIsExplicitAndActiveCaptureCannotBeOverwritten()
    {
        var profile = new TimberbornFrameProfile();
        profile.Execute("qa-frame-profile start 300");
        Assert.Throws<InvalidOperationException>(() => profile.Execute("qa-frame-profile start 5"));
        for (int i = 0; i <= 120000; i++) profile.Sample(i / 1000.0);
        string result = profile.Execute("qa-frame-profile status");
        Assert.Contains("profile_state=capacity_reached", result);
        Assert.Contains("samples=120000", result);
        Assert.Contains("profile_state=capturing", profile.Execute("qa-frame-profile start 5"));
    }

    [Theory]
    [InlineData("qa-frame-profile start 0")]
    [InlineData("qa-frame-profile start 301")]
    [InlineData("qa-frame-profile start NaN")]
    [InlineData("qa-frame-profile start 5 extra")]
    public void RejectsInvalidBounds(string command) =>
        Assert.Throws<ArgumentException>(() => new TimberbornFrameProfile().Execute(command));
}
