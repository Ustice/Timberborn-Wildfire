using Wildfire.Timberborn.Audio;

namespace Wildfire.Timberborn.Tests;

public sealed class IncidentMixerTests
{
    private const int Bar = ScoreTransport.Bar;

    private static float[] Constant(float sample)
    {
        var result = new float[Bar * 4];
        Array.Fill(result, sample);
        return result;
    }

    private static IncidentMixer Fixture()
    {
        var layers = new ScoreLayers(Constant(.5f), Constant(0), Constant(.2f), Constant(.25f),
            Constant(.05f), Constant(.1f), new NativeCues());
        return new(new([Constant(.1f), Constant(.2f), Constant(.3f), Constant(.4f), Constant(.1f)], null, layers));
    }

    private static float[] Render(IncidentMixer mixer, int frames)
    {
        var samples = new float[frames * 2];
        mixer.Render(samples);
        return samples;
    }

    [Fact]
    public void EntryAndPassageChangesFollowTheAudioClockAcrossBuffers()
    {
        var mixer = Fixture();
        mixer.Request(Passage.Spark, ScoreColor.Clear, .5f);
        var opening = Render(mixer, 24000 + 123);
        Assert.Equal(.5f, opening[0]);
        Assert.Equal(0f, opening[48000]);
        mixer.Request(Passage.Crisis, ScoreColor.Clear, 0);
        var rise = Render(mixer, Bar + Bar / 2 - 123 + 1);
        Assert.Equal(.1f, rise[2 * (Bar - 123)]);
        Assert.Equal(.4f, rise[^1]);
        Assert.Equal(rise[^2], rise[^1]);
    }

    [Fact]
    public void AContinuousFireDoesNotFadeInAgainAtTenMinutes()
    {
        var mixer = Fixture();
        mixer.Request(Passage.Spark, ScoreColor.Clear, 0);
        var bar = new float[Bar * 2];
        mixer.Render(bar);
        Assert.Equal(0f, bar[0]);
        for (int i = 1; i < 600 * ScoreFiles.Rate / Bar; i++) mixer.Render(bar);

        Assert.Equal(.1f, bar[^1]);
        mixer.Render(bar);
        Assert.Equal(.1f, bar[0]);
        Assert.Equal(.1f, bar[1]);
    }

    [Fact]
    public void ResponseEndsWithAnExhaleAndTaintedAshExtendsTheEnding()
    {
        var mixer = Fixture();
        mixer.Request(Passage.Spread, ScoreColor.Crew | ScoreColor.Tainted, 0);
        Assert.Equal(.5f, Render(mixer, 5 * Bar)[^1], 4);
        mixer.Request(Passage.Relief, ScoreColor.Tainted, 0);
        Assert.Equal(.45f, Render(mixer, Bar)[^1], 4);
        Assert.Equal(.1f, Render(mixer, 2 * Bar)[^1], 4);
        Assert.False(mixer.Finished);
        Assert.Equal(0, Render(mixer, 5 * Bar + 1)[^1]);
        Assert.True(mixer.Finished);
        mixer.Request(Passage.Spark, ScoreColor.Clear, 0);
        Assert.Equal(.1f, Render(mixer, Bar)[^1]);
        Assert.False(mixer.Finished);
    }

    [Fact]
    public void FlareUpInterruptsReliefAndTheNextEndingCompletesOnce()
    {
        var mixer = Fixture();
        mixer.Request(Passage.Spark, ScoreColor.Clear, 0);
        Render(mixer, Bar);
        mixer.Request(Passage.Relief, ScoreColor.Clear, 0);
        Render(mixer, Bar);
        mixer.Request(Passage.Building, ScoreColor.Drought, 0);
        Assert.Equal(.35f, Render(mixer, 5 * Bar)[^1], 4);
        Assert.False(mixer.Finished);
        mixer.Request(Passage.Relief, ScoreColor.Clear, 0);
        Render(mixer, 2 * Bar);
        Assert.True(mixer.Finished);
        Assert.All(Render(mixer, 512), sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void SteadyStateAudioThreadDoesNotAllocate()
    {
        var mixer = Fixture();
        var output = new float[1024];
        mixer.Request(Passage.Crisis, ScoreColor.Crew | ScoreColor.Badtide, 0);
        // Use a dedicated thread like the player. Warm an entire four-bar
        // transition before measuring, keeping test-runner work out of the interval.
        long allocated = -1;
        var audio = new Thread(() =>
        {
            for (int i = 0; i < 500; i++) mixer.Render(output);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++) mixer.Render(output);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        });
        audio.Start();
        audio.Join();
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void MarksRequireMatchingLengthDirectionAndTimeWindow()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "river\t480000\t48000\tout\nriver\t480000\t96000\tin\n");
            var cues = NativeCues.Load(file);
            Assert.Equal(1, cues.Fade("river", 480000, 0, true));
            Assert.Equal(2, cues.Fade("river", 480000, 0, false));
            Assert.Equal(2.25f, cues.Fade("river", 480001, 0, true));
            Assert.Equal(3, cues.Fade("river", 480000, 96000, false));
            Assert.Equal(3, cues.Fade("other", 480000, 0, false));
        }
        finally { File.Delete(file); }
    }
}
