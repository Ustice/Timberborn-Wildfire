namespace Ustice.Counterpoint.Tests;

public sealed class StereoWaveTests
{
    private static MemoryStream Wave()
    {
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(54);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(44100);
        writer.Write(176400);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("JUNK"u8);
        writer.Write(1);
        writer.Write((short)0);
        writer.Write("data"u8);
        writer.Write(8);
        writer.Write(short.MinValue);
        writer.Write(short.MaxValue);
        writer.Write((short)-16384);
        writer.Write((short)16384);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void PreservesStereoAndSkipsPaddedMetadata()
    {
        using var stream = Wave();
        Assert.Equal([-1f, 32767f / 32768, -.5f, .5f], StereoWave.Read(stream, 44100));
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void RejectsIncorrectRateOversizeAndTruncation()
    {
        using var stream = Wave();
        Assert.Throws<InvalidDataException>(() => StereoWave.Read(stream, 48000));
        stream.Position = 0;
        Assert.Throws<InvalidDataException>(() => StereoWave.Read(stream, 44100, maxFrames: 1));
        stream.Position = 0;
        stream.SetLength(stream.Length - 1);
        Assert.Throws<InvalidDataException>(() => StereoWave.Read(stream, 44100));
    }
}
