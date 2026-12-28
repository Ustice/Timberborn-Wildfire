using System.Collections;
using System.Diagnostics;
using UnityEngine;

namespace Wildfire.Research;

// Observe the tick frame only. WaitForEndOfFrame resumes after rendering
// commands, before the next update. It cannot measure display presentation.
public sealed class FrameTail : MonoBehaviour
{
    internal readonly (int Frame, long Late, long End)[] Samples = new (int, long, long)[TickPhases.Capacity];
    private int _tick;

    internal void Observe(int tick)
    {
        _tick = tick;
        Samples[tick - 1].Frame = Time.frameCount;
    }

    private void LateUpdate()
    {
        if (_tick > 0) Samples[_tick - 1].Late = Stopwatch.GetTimestamp();
    }

    private IEnumerator Start()
    {
        var end = new WaitForEndOfFrame();
        while (true)
        {
            yield return end;
            if (_tick == 0) continue;
            ref var sample = ref Samples[_tick - 1];
            if (sample.Frame == Time.frameCount) sample.End = Stopwatch.GetTimestamp();
            _tick = 0;
        }
    }
}
