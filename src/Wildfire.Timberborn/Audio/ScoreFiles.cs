using System.IO;

namespace Wildfire.Timberborn.Audio;

// Read aligned stereo PCM16 sections off the main thread. Original sketches
// still use a single file with four ten-second cuts and a coda.
internal sealed record ScoreFiles(float[][] Sections, float[]? Accident, ScoreLayers? Layers = null)
{
    internal const int Rate = 48000;
    internal const int Channels = 2;
    private const int SamplesPerSecond = Rate * Channels;

    internal static ScoreFiles Read(string folder)
    {
        float[][] sections;
        if (File.Exists(Path.Combine(folder, "spark.wav")))
        {
            sections = new float[(int)Passage.Silent][];
            for (int i = 0; i < sections.Length; i++)
            {
                string file = ((Passage)i).ToString().ToLowerInvariant() + ".wav";
                using var part = File.OpenRead(Path.Combine(folder, file));
                sections[i] = ReadWave(part, WaveKind.Passage)[0];
            }
        }
        else
        {
            using var theme = File.OpenRead(Path.Combine(folder, "theme.wav"));
            sections = ReadWave(theme, WaveKind.Sketch);
        }
        var layers = ScoreLayers.Load(folder);
        string name = Path.Combine(folder, "accident.wav");
        if (!File.Exists(name)) return new(sections, null, layers);
        using var cue = File.OpenRead(name);
        return new(sections, ReadWave(cue, WaveKind.Cue)[0], layers);
    }

    internal enum WaveKind { Sketch, Cue, Passage }

    internal static float[][] ReadWave(Stream input, WaveKind kind)
    {
        using var reader = new BinaryReader(input, System.Text.Encoding.ASCII, leaveOpen: true);
        if (reader.ReadUInt32() != 0x46464952 || reader.ReadUInt32() + 8L != input.Length ||
            reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("Expected RIFF WAVE.");
        bool format = false;
        while (input.Position + 8 <= input.Length)
        {
            uint tag = reader.ReadUInt32(), length = reader.ReadUInt32();
            long next = input.Position + length + (length & 1);
            if (next > input.Length) throw new InvalidDataException("Truncated score chunk.");
            if (tag == 0x20746d66) // fmt
                format = length >= 16 && reader.ReadUInt16() == 1 && reader.ReadUInt16() == Channels &&
                    reader.ReadUInt32() == Rate && reader.ReadUInt32() == Rate * 4 &&
                    reader.ReadUInt16() == 4 && reader.ReadUInt16() == 16;
            if (tag == 0x61746164) // data
            {
                if (!format || length % 4 != 0) throw new InvalidDataException("Use stereo PCM16 at 48 kHz.");
                return ReadSections(reader, checked((int)(length / 2)), kind);
            }
            input.Position = next;
        }
        throw new InvalidDataException("No score samples.");
    }

    private static float[][] ReadSections(BinaryReader reader, int remaining, WaveKind kind)
    {
        bool theme = kind == WaveKind.Sketch;
        int minimum = theme ? 41 * SamplesPerSecond : SamplesPerSecond / 10;
        int maximum = (kind == WaveKind.Cue ? 8 : 60) * SamplesPerSecond;
        if (remaining < minimum || remaining > maximum) throw new InvalidDataException("Unexpected score length.");
        var sections = new float[theme ? 5 : 1][];
        var block = new byte[32768];
        for (int i = 0; i < sections.Length; ++i)
        {
            int count = i == sections.Length - 1 ? remaining : 10 * SamplesPerSecond;
            var samples = sections[i] = new float[count];
            for (int start = 0; start < count;)
            {
                int bytes = Math.Min(block.Length, 2 * (count - start));
                for (int read = 0; read < bytes;)
                {
                    int n = reader.Read(block, read, bytes - read);
                    if (n == 0) throw new EndOfStreamException();
                    read += n;
                }
                for (int j = 0; j < bytes; j += 2)
                    samples[start++] = (short)(block[j] | block[j + 1] << 8) / 32768f;
            }
            remaining -= count;
            if (kind == WaveKind.Passage) continue;
            // A very short taper at each edge prevents waveform discontinuities on repeat.
            const int ramp = Rate / 50;
            for (int j = 0; j < ramp; ++j)
            for (int channel = 0; channel < Channels; ++channel)
            {
                int offset = j * Channels + channel;
                samples[offset] *= (float)j / ramp;
                samples[count - 1 - offset] *= (float)j / ramp;
            }
        }
        return sections;
    }
}
