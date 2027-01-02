namespace Ustice.Counterpoint.Tests;

public sealed class ScoreMixerTests
{
    private static float[] Audio(int frames, float value = 0) =>
        Enumerable.Repeat(value, 2 * frames).ToArray();

    private static float[] Render(ScoreMixer mixer, int frames, int block = 17)
    {
        var result = new float[frames * 2];
        for (int i = 0; i < frames; i += block)
            mixer.Render(result.AsSpan(2 * i, 2 * Math.Min(frames - i, block)));
        return result;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(41)]
    public void ArbitraryCallbackSizesPreserveIntroLoopSwitchAndEnding(int block)
    {
        static float[] Run(int size)
        {
            var loop = Enumerable.Range(0, 30).Select(i => i * .01f).ToArray();
            var mixer = new ScoreMixer(5, [loop, Audio(10, .5f)], Audio(8, -.2f),
                [new Layer(loop, 3)], intro: Audio(3, .125f));
            mixer.Play(0, [.2f], introFrames: 3);
            var start = Render(mixer, 17, size);
            Assert.Equal(.125f, start[0]);
            Assert.Equal(.125f, start[5]);
            mixer.Play(1, [1]);
            var middle = Render(mixer, 22, size);
            mixer.Resolve([0], extraFrames: 3);
            var end = Render(mixer, 20, size);
            Assert.True(mixer.Finished);
            Assert.Equal(0, end[^1]);
            return [.. start, .. middle, .. end];
        }
        Assert.Equal(Run(100), Run(block));
    }

    [Fact]
    public void RequestsAreSnapshotsAndOnlyTheLatestWinsAtTheBar()
    {
        var mixer = new ScoreMixer(4, [Audio(4, .1f), Audio(4, .4f), Audio(4, .6f)],
            Audio(4), [new Layer(Audio(4, .2f), 1)]);
        float[] gains = [0];
        mixer.Play(0, gains);
        Render(mixer, 2);
        mixer.Play(2, gains);
        gains[0] = 1;
        mixer.Play(1, gains);
        gains[0] = 0;
        var samples = Render(mixer, 6);
        Assert.Equal(.1f, samples[3]);
        Assert.Equal(.3f, samples[4], 5);
        Assert.Equal(.45f, samples[6], 5);
        Assert.Equal(.6f, samples[8], 5);
        mixer.Stop();
        Assert.All(Render(mixer, 7), v => Assert.Equal(0, v));
    }

    [Fact]
    public void LayersCanFollowTheClockOrStartOnEntry()
    {
        var loop = new float[] { .1f, .2f, .1f, .2f, .3f, .4f, .3f, .4f };
        var mixer = new ScoreMixer(2, [Audio(2)], Audio(4),
            [new Layer(loop, 1), new Layer(loop, 1, restartOnEntry: true)]);
        mixer.Play(0, [0, 0]);
        Render(mixer, 2);
        mixer.Play(0, [1, 1]);
        var first = Render(mixer, 2);
        Assert.Equal(.4f, first[0]);
        Assert.Equal(.6f, first[1]);
        mixer.Play(0, [0, 0]);
        Render(mixer, 2);
        mixer.Play(0, [1, 1]);
        Assert.Equal(first, Render(mixer, 2));
    }

    [Fact]
    public void EndingRemembersLayersUntilItFinishesAndCanBeInterrupted()
    {
        var mixer = new ScoreMixer(4, [Audio(4)], Audio(8),
            [new Layer(Audio(4), 1, endingAccent: Audio(8, .5f))]);
        mixer.Play(0, [1]);
        Render(mixer, 4);
        mixer.Resolve([0]);
        Assert.Equal(.5f, Render(mixer, 4)[^1]);
        mixer.Play(0, [0]);
        Assert.Equal(0, Render(mixer, 4)[^1]);
        Assert.False(mixer.Finished);
        mixer.Resolve([0]);
        Assert.Equal(.5f, Render(mixer, 8)[6]);
        Assert.True(mixer.Finished);
        Assert.All(Render(mixer, 4), v => Assert.Equal(0, v));
        mixer.Play(0, [0]);
        Render(mixer, 4);
        Assert.False(mixer.Finished);
        mixer.Resolve([0]);
        Assert.All(Render(mixer, 8), v => Assert.Equal(0, v));
    }

    [Fact]
    public void ClockDoesNotReapplyAttackAfterTenMinutes()
    {
        var mixer = new ScoreMixer(7, [Audio(21, .5f)], Audio(7));
        mixer.Play(0);
        var block = new float[4096];
        mixer.Render(block);
        // Cross the former 600 second reset at 48 kHz, mid-bar on this grid.
        for (int i = 0; i < 14061; i++) mixer.Render(block);
        mixer.Render(block);
        Assert.All(block, v => Assert.Equal(.5f, v));
    }

    [Fact]
    public void InvalidAudioAndCommandsAreRejectedBeforeTheyCanReachPlayback()
    {
        Assert.Throws<ArgumentException>(() => new ScoreMixer(4, [Audio(5)], Audio(4)));
        Assert.Throws<ArgumentException>(() => new ScoreMixer(4, [Audio(4)], []));
        Assert.Throws<ArgumentException>(() => new ScoreMixer(4, [Audio(4)], Audio(4), [new Layer(Audio(1), 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Layer(Audio(4), 0));
        var mixer = new ScoreMixer(4, [Audio(4)], Audio(4), [new Layer(Audio(4), 1)]);
        Assert.Throws<ArgumentException>(() => mixer.Play(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Play(-1, [0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Play(0, [float.NaN]));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Play(0, [0], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Resolve([1.1f]));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Resolve([0], -1));
        Assert.Throws<ArgumentException>(() => mixer.Render(new float[1]));
        Assert.All(Render(mixer, 20), v => Assert.Equal(0, v));
    }
}
