using System;
using System.IO;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Wildfire.Research;

// Private update-to-update wall intervals. Sample before the observer does any work.
// Revision changes describe the interval ending here. Captures belong to the next one.
internal static class FrameWatch
{
#if WILDFIRE_FRAME_TRACE
    private static readonly (int Frame, long Timestamp, long Revision, int Collections, int Capture)[] Samples =
        new (int, long, long, int, int)[120000];
    private static int count, capture;
#endif

    internal static void Observe(long revision)
    {
#if WILDFIRE_FRAME_TRACE
        if (count == Samples.Length) throw new InvalidOperationException("Frame trace exceeded its sample budget");
        Samples[count++] = (Time.frameCount, Stopwatch.GetTimestamp(), revision,
            GC.CollectionCount(GC.MaxGeneration), capture);
        capture = 0;
#endif
    }

    internal static void Saving()
    {
#if WILDFIRE_FRAME_TRACE
        capture |= 1;
#endif
    }

    internal static void Screenshot(string path)
    {
#if WILDFIRE_FRAME_TRACE
        capture |= 2;
#endif
        ScreenCapture.CaptureScreenshot(path);
    }

    internal static void Finish()
    {
#if WILDFIRE_FRAME_TRACE
#if WILDFIRE_QUIET_TRACE
        Wildfire.Timberborn.Runtime.QuietDispatchTrace.Finish(Path.Combine(GroveDrill.Directory, "dispatch.tsv"));
#endif
        using var output = new StreamWriter(Path.Combine(GroveDrill.Directory, "frames.tsv"));
        output.WriteLine($"frequency\t{Stopwatch.Frequency}");
        for (int i = 0; i < count; i++)
        {
            var s = Samples[i];
            output.WriteLine($"{s.Frame}\t{s.Timestamp}\t{s.Revision}\t{s.Collections}\t{s.Capture}");
        }
#endif
    }
}
