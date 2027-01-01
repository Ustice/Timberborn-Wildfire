using Wildfire.Timberborn.Audio;

namespace Wildfire.Timberborn.Tests;

public sealed class FireScoreTests
{
    [Fact]
    public void EscalateImmediatelyButWaitForContainmentAndPlayReliefOnce()
    {
        var score = new FireScore();
        score.Advance(0, default, 10);
        Assert.Equal(Passage.Silent, score.Current);
        score.Advance(1, default, .1f);
        Assert.Equal(Passage.Spark, score.Current);
        score.Advance(4, default, .1f);
        Assert.Equal(Passage.Spread, score.Current);
        score.Advance(1, new(false, true), .1f);
        Assert.Equal(Passage.Building, score.Current);
        score.Advance(20, default, .1f);
        Assert.Equal(Passage.Crisis, score.Current);
        score.Advance(19, default, 2);
        Assert.Equal(Passage.Crisis, score.Current);
        score.Advance(19, default, 1);
        Assert.Equal(Passage.Building, score.Current);
        score.Advance(0, default, 1);
        Assert.Equal(Passage.Building, score.Current);
        score.Advance(0, default, 1);
        Assert.Equal(Passage.Relief, score.Current);
        score.Advance(1, default, .1f);
        score.FinishRelief();
        Assert.Equal(Passage.Spark, score.Current);
        score.Advance(0, default, 2);
        score.FinishRelief();
        score.Advance(0, default, 5);
        Assert.Equal(Passage.Silent, score.Current);
    }

    [Fact]
    public void WorkshopStingHasItsOwnCooldown()
    {
        var score = new FireScore();
        Assert.False(score.Advance(4, new(false, true), 1));
        Assert.True(score.Advance(4, new(true, true), 1));
        Assert.False(score.Advance(4, new(true, true), 19));
        Assert.True(score.Advance(4, new(true, false), 1));
    }

    [Fact]
    public void NativeLevelDoesNotCompoundAndRespectsOutsideChanges()
    {
        var half = new MusicLevel().Duck(.8f, .5f);
        Assert.Equal(.4f, half.Applied);
        Assert.Equal(half, half.Duck(half.Applied, .5f));
        var muted = half.Duck(half.Applied, 1);
        Assert.Equal(0, muted.Applied);
        Assert.Equal(.8f, muted.Restore(0));
        Assert.Equal(.3f, muted.Restore(.3f));
        Assert.Equal(.15f, muted.Duck(.3f, .5f).Applied);
    }

    [Fact]
    public void RejectTruncatedOrWrongFormatAudioBeforeUse()
    {
        var wave = Wave(1);
        using var valid = new MemoryStream(wave);
        var clip = Assert.Single(ScoreFiles.ReadWave(valid, ScoreFiles.WaveKind.Cue));
        Assert.Equal(96000, clip.Length);
        Assert.Equal(0f, clip[0]);
        Assert.Equal(.5f, clip[5000]);
        Assert.Equal(0f, clip[^1]);
        Assert.Throws<InvalidDataException>(() => ScoreFiles.ReadWave(new MemoryStream(wave), ScoreFiles.WaveKind.Sketch));
        Assert.Throws<InvalidDataException>(() => ScoreFiles.ReadWave(new MemoryStream(wave[..^1]), ScoreFiles.WaveKind.Cue));
        wave[22] = 1;
        Assert.Throws<InvalidDataException>(() => ScoreFiles.ReadWave(new MemoryStream(wave), ScoreFiles.WaveKind.Cue));
    }

    [Fact]
    public void SplitAtTenSecondsAndPreserveTheLongerReliefTail()
    {
        using var wave = new MemoryStream(Wave(56));
        var parts = ScoreFiles.ReadWave(wave, ScoreFiles.WaveKind.Sketch);
        Assert.Equal([10, 10, 10, 10, 16], parts.Select(p => p.Length / 96000));
        Assert.All(parts, p => Assert.Equal(0, p[^1]));
    }

    private static byte[] Wave(int seconds)
    {
        int size = 192000 * seconds;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(size + 36);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(48000);
        writer.Write(192000);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(size);
        for (int i = 0; i < size; i += 2) writer.Write((short)16384);
        return stream.ToArray();
    }
}
