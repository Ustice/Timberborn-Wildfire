using Wildfire.Timberborn.Audio;

namespace Wildfire.Timberborn.Tests;

public sealed class ScoreTransportTests
{
    private const int Bar = ScoreTransport.Bar * ScoreFiles.Channels;
    private static readonly float[][] Parts = Enumerable.Range(0, 5)
        .Select(i => Enumerable.Range(0, 4 * Bar).Select(n => (float)(i + 1) * .05f + n * 1e-7f).ToArray())
        .ToArray();

    [Fact]
    public void ExactRepeatPreservesEverySampleAcrossUnevenCallbackBlocks()
    {
        foreach (var stage in new[] { Passage.Spark, Passage.Spread, Passage.Building, Passage.Crisis })
        {
            var player = new ScoreTransport(Parts) { Requested = stage };
            var part = Parts[(int)stage];
            var buffer = new float[1738];
            for (int i = 0; i < part.Length * 3; i += buffer.Length)
            {
                player.Render(buffer);
                int start = i % part.Length;
                int count = Math.Min(part.Length - start, buffer.Length);
                Assert.True(buffer.AsSpan(0, count).SequenceEqual(part.AsSpan(start, count)));
                Assert.True(buffer.AsSpan(count).SequenceEqual(part.AsSpan(0, buffer.Length - count)));
            }
        }
    }

    [Fact]
    public void CrossfadeIsIndependentOfBlockSizeAndReturnsToNextPhrase()
    {
        var player = new ScoreTransport(Parts) { Requested = Passage.Spark };
        var split = new ScoreTransport(Parts) { Requested = Passage.Spark };
        var output = new float[2 * Bar];
        foreach (var stage in new[] { Passage.Spark, Passage.Crisis, Passage.Building, Passage.Spread, Passage.Spark })
        {
            player.Requested = split.Requested = stage;
            player.Render(output);
            var a = new float[Bar + 514];
            var b = new float[Bar - 514];
            split.Render(a);
            split.Render(b);
            Assert.True(output.AsSpan(0, a.Length).SequenceEqual(a));
            Assert.True(output.AsSpan(a.Length).SequenceEqual(b));
        }
        // Spark was heard for two complete pairs before ramping to Crisis.
        player.Render(output);
        Assert.Equal(Parts[0][0], output[0]);
        player.Requested = Passage.Spread;
        player.Render(output);
        Assert.Equal(Parts[0][2 * Bar], output[0]);
        player.Render(output);
        Assert.Equal(Parts[1][2 * Bar], output[0]);
    }

    [Fact]
    public void LatestRequestWinsAtPickupButCannotInterruptAnExistingPickup()
    {
        var player = new ScoreTransport(Parts) { Requested = Passage.Building };
        player.Render(new float[Bar / 2]);
        player.Requested = Passage.Crisis;
        player.Render(new float[Bar / 2]);
        player.Requested = Passage.Spread;
        player.Render(new float[Bar / 2]);
        player.Requested = Passage.Relief;
        var block = new float[Bar];
        player.Render(block);
        Assert.Equal(Parts[1][0], block[Bar / 2]);
        Assert.False(player.Finished);
    }

    [Fact]
    public void ReliefCanBeInterruptedOrFinishOnceAndRearm()
    {
        var player = new ScoreTransport(Parts) { Requested = Passage.Crisis };
        player.Render(new float[Bar]);
        player.Requested = Passage.Relief;
        player.Render(new float[2 * Bar]);
        player.Requested = Passage.Spread;
        var buffer = new float[2 * Bar];
        player.Render(buffer);
        Assert.Equal(Parts[1][0], buffer[Bar]);
        player.Requested = Passage.Relief;
        player.Render(new float[5 * Bar + 40]);
        Assert.True(player.Finished);
        player.Render(buffer);
        Assert.DoesNotContain(buffer, v => v != 0);
        player.Requested = Passage.Spark;
        player.Render(buffer);
        Assert.False(player.Finished);
        Assert.Equal(Parts[0][0], buffer[0]);
    }

    [Fact]
    public void RejectBrokenLoopLengthsBeforePlayback()
    {
        var broken = Parts.ToArray();
        broken[1] = new float[3 * Bar];
        Assert.Throws<ArgumentException>(() => new ScoreTransport(broken));
    }
}
