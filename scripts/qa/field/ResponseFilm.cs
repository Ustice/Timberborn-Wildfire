using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Wildfire.Research;

// Buffer a capped crop from the game framebuffer. Encode only after the trial
// is paused so compression never blocks the handoff or the flight.
public sealed class ResponseFilm : MonoBehaviour
{
    private readonly List<Texture2D> frames = new();
    public string Segment { get; set; } = "FILM";

    public float FramePeriod { get; set; }

    private IEnumerator Start()
    {
        var end = new WaitForEndOfFrame();
        float first = Time.time;
        for (int index = 0; index < 112; index++)
        {
            do { yield return end; } while (Time.time < first + index * FramePeriod);
            var image = new Texture2D(1240, 760, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(340, 172, 1240, 760), 0, 0, false);
            frames.Add(image);
            Debug.Log($"{Segment} {index} {Time.time:F4}");
        }
    }

    public void Save(string folder)
    {
        StopAllCoroutines();
        for (int i = 0; i < frames.Count; i++)
        {
            File.WriteAllBytes(Path.Combine(folder, $"pour-{i:D3}.jpg"), frames[i].EncodeToJPG(96));
            Destroy(frames[i]);
        }
        frames.Clear();
    }
}
