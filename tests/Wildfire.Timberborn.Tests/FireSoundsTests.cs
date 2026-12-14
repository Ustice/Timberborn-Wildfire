using Wildfire.Timberborn.Audio;

namespace Wildfire.Timberborn.Tests;

public sealed class FireSoundsTests
{
    [Fact]
    public void GroveLoopsWithoutALargeStep()
    {
        var samples = CheckClip(FireSounds.Grove);
        Assert.InRange(Math.Abs(samples[^1] - samples[0]), 0f, .3f);
    }

    [Fact]
    public void SprayFadesAtBothEnds() => CheckOneShot(FireSounds.Spray);

    [Fact]
    public void CoughFadesAtBothEnds() => CheckOneShot(FireSounds.Cough);

    private static void CheckOneShot(Func<float[]> generate)
    {
        var samples = CheckClip(generate);
        Assert.Equal(0f, samples[0]);
        Assert.InRange(Math.Abs(samples[^1]), 0f, .001f);
    }

    private static float[] CheckClip(Func<float[]> generate)
    {
        var samples = generate();
        Assert.Equal(samples, generate());
        Assert.True(samples.All(float.IsFinite));
        Assert.InRange(samples.Max(v => Math.Abs(v)), .05f, .999f);
        Assert.True(samples.Average(v => v * v) > .0001f);
        return samples;
    }
}
