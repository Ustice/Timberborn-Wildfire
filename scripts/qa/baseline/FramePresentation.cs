using System;
using System.IO;
using UnityEngine;

namespace Wildfire.Research;

// Only the explicit presentation sweep asks Unity for delayed frame timings.
// Store the retrieval frame. The analysis joins by CPU timestamp, never by row.
internal sealed class FramePresentation(int capacity)
{
    private readonly FrameTiming[] _latest = new FrameTiming[1];
    private readonly (int Frame, FrameTiming Data)[] _rows = new (int, FrameTiming)[capacity];
    private int _count;

    internal void Sample(bool measuring)
    {
        if (!FrameTimingManager.IsFeatureEnabled())
            throw new InvalidOperationException("Frame timings unavailable in this player.");
        FrameTimingManager.CaptureFrameTimings();
        uint found = FrameTimingManager.GetLatestTimings(1, _latest);
        if (!measuring) return;
        if (found != 1) throw new InvalidDataException("Missing Unity frame timing.");
        _rows[_count++] = (Time.frameCount, _latest[0]);
    }

    internal void Write()
    {
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "presentation.tsv"));
        file.WriteLine($"frequency\t{FrameTimingManager.GetCpuTimerFrequency()}");
        for (int i = 0; i < _count; i++)
        {
            var (frame, data) = _rows[i];
            file.WriteLine(FormattableString.Invariant(
                $"{frame}\t{data.frameStartTimestamp}\t{data.cpuTimePresentCalled}\t{data.cpuFrameTime:R}\t{data.cpuMainThreadPresentWaitTime:R}\t{data.cpuRenderThreadFrameTime:R}\t{data.gpuFrameTime:R}"));
        }
    }
}
