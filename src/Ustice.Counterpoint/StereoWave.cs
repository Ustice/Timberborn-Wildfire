using System.IO;

namespace Ustice.Counterpoint;

/// <summary>Load little-endian stereo PCM16 WAV into interleaved floats before playback.</summary>
#if !COUNTERPOINT_EMBEDDED
public
#endif
static class StereoWave
{
    public static float[] Load(string path, int sampleRate, int maxFrames = int.MaxValue / 2)
    {
        using var stream = File.OpenRead(path);
        return Read(stream, sampleRate, maxFrames);
    }

    /// <summary>Read a seekable stream positioned at its beginning. Leaves the stream open.</summary>
    public static float[] Read(Stream input, int sampleRate, int maxFrames = int.MaxValue / 2)
    {
        if (sampleRate <= 0 || sampleRate > int.MaxValue / 4) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (maxFrames <= 0) throw new ArgumentOutOfRangeException(nameof(maxFrames));
        using var reader = new BinaryReader(input, System.Text.Encoding.ASCII, leaveOpen: true);
        if (input.Length < 12 || reader.ReadUInt32() != 0x46464952 || reader.ReadUInt32() + 8L != input.Length ||
            reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("Expected RIFF WAVE.");
        bool format = false;
        while (input.Position + 8 <= input.Length)
        {
            uint tag = reader.ReadUInt32(), length = reader.ReadUInt32();
            long next = input.Position + length + (length & 1);
            if (next > input.Length) throw new InvalidDataException("Truncated WAV chunk.");
            if (tag == 0x20746d66) // fmt
                format = length >= 16 && reader.ReadUInt16() == 1 && reader.ReadUInt16() == 2 &&
                    reader.ReadUInt32() == sampleRate && reader.ReadUInt32() == sampleRate * 4 &&
                    reader.ReadUInt16() == 4 && reader.ReadUInt16() == 16;
            if (tag == 0x61746164) // data
            {
                if (!format || length % 4 != 0) throw new InvalidDataException($"Use stereo PCM16 at {sampleRate} Hz.");
                if (length == 0 || length / 4 > maxFrames) throw new InvalidDataException("Unexpected WAV length.");
                return Decode(reader, (int)(length / 2));
            }
            input.Position = next;
        }
        throw new InvalidDataException("No WAV samples.");
    }

    private static float[] Decode(BinaryReader reader, int count)
    {
        var samples = new float[count];
        var block = new byte[32768];
        for (int start = 0; start < count;)
        {
            int bytes = 2 * Math.Min(block.Length / 2, count - start);
            for (int read = 0; read < bytes;)
            {
                int n = reader.Read(block, read, bytes - read);
                if (n == 0) throw new EndOfStreamException();
                read += n;
            }
            for (int j = 0; j < bytes; j += 2)
                samples[start++] = (short)(block[j] | block[j + 1] << 8) / 32768f;
        }
        return samples;
    }
}
