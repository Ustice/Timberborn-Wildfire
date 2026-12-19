using System.IO;
using Timberborn.CameraSystem;
using UnityEngine;

namespace Wildfire.Research;

// Read the native fader during the same fire. No mixer or system volume writes.
internal sealed class FireZoomWatch(CameraService camera)
{
    private static readonly float[] Stops = { -6, 0, 5, -6 };
    private int stop, frames;
    private Vector3 target;
    private float near, middle, far;

    internal void Observe()
    {
        if (stop == Stops.Length) return;
        if (frames == 0)
        {
            if (stop == 0) target = camera.GetCurrentState().Target;
            camera.RestoreState(new CameraState(target, Stops[stop], 12, 46));
        }
        if (++frames < 42) return;
        var source = GameObject.Find("Wildfire Crackle")?.GetComponent<AudioSource>();
        if (!source || !source.isPlaying || source.volume == 0)
            throw new InvalidDataException("Expected an active fire loop");
        var group = source.outputAudioMixerGroup;
        if (group.name != "Building" || !group.audioMixer.GetFloat("Building_Volume", out var db))
            throw new InvalidDataException("Fire missed the native zoom fader");
        foreach (var name in new[] { "Roar", "Gust" })
            if (GameObject.Find("Wildfire " + name).GetComponent<AudioSource>().outputAudioMixerGroup != group)
                throw new InvalidDataException("Fire layers use different mixers");
        Debug.Log($"FIRE_ZOOM level={camera.ZoomLevel} group={group.name} dB={db:R}");
        if (stop == 0) near = db;
        if (stop == 1) middle = db;
        if (stop == 2) far = db;
        if (++stop == Stops.Length)
        {
            if (!(near > middle + 3 && middle > far + 10 && Mathf.Abs(near - db) < 2))
                throw new InvalidDataException("Unexpected camera attenuation");
            Debug.Log("FIRE_ZOOM complete");
        }
        frames = 0;
    }
}
