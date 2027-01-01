using System.IO;

namespace Wildfire.Timberborn.Audio;

// The prototype pack is deliberately narrow. Files are 48 kHz stereo PCM16.
// Split on a worker so Unity only needs to upload each section once.
internal sealed record ScoreFiles(float[][] Sections, float[]? Accident)
{
    internal const int Rate = 48000;
    internal const int Channels = 2;
    private const int SamplesPerSecond = Rate * Channels;

    internal static ScoreFiles Read(string folder)
    {
        using var theme = File.OpenRead(Path.Combine(folder, "theme.wav"));
        var sections = ReadWave(theme, theme: true);
        string name = Path.Combine(folder, "accident.wav");
        if (!File.Exists(name)) return new(sections, null);
        using var cue = File.OpenRead(name);
        return new(sections, ReadWave(cue, theme: false)[0]);
    }

    internal static float[][] ReadWave(Stream input, bool theme)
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
                return ReadSections(reader, checked((int)(length / 2)), theme);
            }
            input.Position = next;
        }
        throw new InvalidDataException("No score samples.");
    }

    private static float[][] ReadSections(BinaryReader reader, int remaining, bool theme)
    {
        int minimum = theme ? 41 * SamplesPerSecond : SamplesPerSecond / 10;
        int maximum = (theme ? 60 : 8) * SamplesPerSecond;
        if (remaining < minimum || remaining > maximum) throw new InvalidDataException("Unexpected score length.");
        var sections = new float[theme ? 5 : 1][];
        for (int i = 0; i < sections.Length; ++i)
        {
            int count = i == sections.Length - 1 ? remaining : 10 * SamplesPerSecond;
            var samples = sections[i] = new float[count];
            for (int j = 0; j < count; ++j) samples[j] = reader.ReadInt16() / 32768f;
            // A very short taper at each edge prevents waveform discontinuities on repeat.
            const int ramp = Rate / 50;
            for (int j = 0; j < ramp; ++j)
            for (int channel = 0; channel < Channels; ++channel)
            {
                int offset = j * Channels + channel;
                samples[offset] *= (float)j / ramp;
                samples[count - 1 - offset] *= (float)j / ramp;
            }
            remaining -= count;
        }
        return sections;
    }
}
