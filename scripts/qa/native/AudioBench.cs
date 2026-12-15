using UnityEngine;
using Wildfire.Timberborn.Audio;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Exercise the actual Unity clips and spatial sources without a live mixer,
// listener or any playback on the user's desktop.
internal static class AudioBench
{
    internal static void Run()
    {
        Check("Crackle", FireSounds.Crackle(), FireAmbience.Range, true);
        Check("Roar", FireSounds.Roar(), FireAmbience.Range, true);
        Check("Gust", FireSounds.Gust(), FireAmbience.Range, true);
        Check("Spray", FireSounds.Spray(), 18, false);
        Check("Cough", FireSounds.Cough(), 12, false);
        Debug.Log("BENCH audio 3 spatial loops and 2 events, Unity PCM and wrap verified");
    }

    private static void Check(string name, float[] samples, float range, bool loop)
    {
        var source = FireVoices.Create(null, name, samples, range, loop);
        try
        {
            var clip = source.clip;
            Require(!source.playOnAwake && !source.isPlaying && source.loop == loop &&
                source.volume == (loop ? 0 : 1), name + " startup");
            Require(source.spatialBlend == 1 && source.rolloffMode == AudioRolloffMode.Linear &&
                source.dopplerLevel == 0 && source.minDistance == 2 && source.maxDistance == range,
                name + " spatial settings");
            Require(clip.channels == 1 && clip.frequency == FireSounds.Rate && clip.samples == samples.Length,
                name + " format");
            var data = new float[clip.samples];
            int offset = clip.samples - 100;
            Require(clip.GetData(data, offset), name + " PCM read failed");
            for (int i = 0; i < data.Length; i++)
                if (Math.Abs(data[i] - samples[(offset + i) % data.Length]) > .00005f)
                    throw new InvalidDataException(name + " PCM changed at " + i);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(source.clip);
            UnityEngine.Object.DestroyImmediate(source.gameObject);
        }
    }
}
