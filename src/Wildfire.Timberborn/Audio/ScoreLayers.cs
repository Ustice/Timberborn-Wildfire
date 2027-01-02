using System.IO;

namespace Wildfire.Timberborn.Audio;

[Flags]
internal enum ScoreColor { Clear = 0, Crew = 1, Tainted = 2, Drought = 4, Badtide = 8 }

internal sealed record ScoreLayers(float[] Entry, float[] Bank, float[] Crew, float[] Exhale,
    float[] Dry, float[] Water, NativeCues Cues)
{
    internal static ScoreLayers? Load(string folder)
    {
        if (!File.Exists(Path.Combine(folder, "entry.wav"))) return null;
        float[] Part(string name)
        {
            using var f = File.OpenRead(Path.Combine(folder, name + ".wav"));
            var samples = ScoreFiles.ReadWave(f, ScoreFiles.WaveKind.Passage)[0];
            if (samples.Length % (ScoreTransport.Bar * ScoreFiles.Channels) != 0)
                throw new InvalidDataException("Unaligned score layer: " + name);
            return samples;
        }
        return new(Part("entry"), Part("bank"), Part("wardens"), Part("exhale"), Part("dry"),
            Part("taint"), NativeCues.Load(Path.Combine(folder, "cues.tsv")));
    }
}

// For local audio packs only. A mark is the end of a volume ramp, never a seek.
internal sealed class NativeCues
{
    private readonly Dictionary<string, List<Mark>> _tracks = new(StringComparer.Ordinal);
    private readonly record struct Mark(int Length, int Frame, string Use);

    internal static NativeCues Load(string file)
    {
        var map = new NativeCues();
        if (!File.Exists(file)) return map;
        foreach (var row in File.ReadLines(file))
        {
            var fields = row.Split('\t');
            if (fields.Length != 4 || !int.TryParse(fields[1], out int length) ||
                !int.TryParse(fields[2], out int frame) || frame < 0 || frame >= length ||
                fields[3] is not ("in" or "out" or "both"))
                throw new InvalidDataException("Invalid music transition mark.");
            if (!map._tracks.TryGetValue(fields[0], out var list))
                map._tracks.Add(fields[0], list = new());
            list.Add(new(length, frame, fields[3]));
        }
        return map;
    }

    internal float Fade(string track, int length, int position, bool entering)
    {
        float fallback = entering ? 2.25f : 3f;
        if (!_tracks.TryGetValue(track, out var marks)) return fallback;
        float selected = fallback, distance = float.MaxValue;
        foreach (var mark in marks)
        {
            if (mark.Length != length || mark.Use == (entering ? "in" : "out")) continue;
            float delay = (mark.Frame - position) / (float)ScoreFiles.Rate;
            if (delay < (entering ? .55f : .8f) || delay > (entering ? 3.75f : 5f)) continue;
            if (!entering && length - mark.Frame < 2.5f * ScoreFiles.Rate) continue;
            float delta = Math.Abs(delay - fallback);
            if (delta >= distance) continue;
            distance = delta;
            selected = delay;
        }
        return selected;
    }
}
