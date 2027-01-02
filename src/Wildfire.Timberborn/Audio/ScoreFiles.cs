using System.IO;
using Ustice.Counterpoint;

namespace Wildfire.Timberborn.Audio;

// Read aligned stereo PCM16 sections off the main thread. Original sketches
// still use a single file with four ten-second cuts and a coda.
internal sealed record ScoreFiles(float[][] Sections, float[]? Accident, ScoreLayers? Layers = null)
{
    internal const int Rate = 48000;
    internal const int Channels = 2;
    internal const int Bar = Rate * 5 / 4;
    private const int SamplesPerSecond = Rate * Channels;

    internal static void ValidateSections(float[][] parts)
    {
        if (parts.Length != (int)Passage.Silent) throw new ArgumentException("Expected four loops and an ending.");
        for (int i = 0; i < (int)Passage.Relief; i++)
            if (parts[i].Length == 0 || parts[i].Length % (Channels * 2 * Bar) != 0)
                throw new ArgumentException("Each loop must contain whole pairs of bars.");
    }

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
        var samples = StereoWave.Read(input, Rate, (kind == WaveKind.Cue ? 8 : 60) * Rate);
        int minimum = kind == WaveKind.Sketch ? 41 * SamplesPerSecond : SamplesPerSecond / 10;
        if (samples.Length < minimum) throw new InvalidDataException("Unexpected score length.");
        if (kind == WaveKind.Passage) return new[] { samples };
        if (kind == WaveKind.Cue) return new[] { Taper(samples) };

        const int cut = 10 * SamplesPerSecond;
        var sections = new float[5][];
        for (int i = 0; i < sections.Length; ++i)
        {
            int start = i * cut;
            int count = i == sections.Length - 1 ? samples.Length - start : cut;
            sections[i] = Taper(samples.AsSpan(start, count).ToArray());
        }
        return sections;
    }

    // Taper only the early sketches and one-shots. Layered loops already join.
    private static float[] Taper(float[] samples)
    {
        const int ramp = Rate / 50;
        for (int j = 0; j < ramp; ++j)
        for (int channel = 0; channel < Channels; ++channel)
        {
            int offset = j * Channels + channel;
            samples[offset] *= (float)j / ramp;
            samples[samples.Length - 1 - offset] *= (float)j / ramp;
        }
        return samples;
    }
}
