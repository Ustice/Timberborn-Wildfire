using System.Diagnostics;
using System.IO;
using Timberborn.TickSystem;

namespace Wildfire.Research;

// Observe two points in the singleton order around the recorder's late tick.
// StartParallelTick schedules no work. Read the native bucket timer only
// after the game has returned from Ticker.Update.
public sealed class TickPhases : ITickableSingleton, IParallelTickableSingleton
{
    internal const int Capacity = 288;
    private readonly Ticker _ticker;
    private readonly (long Regular, long Late, long Scheduling, long Native)[] _samples =
        new (long, long, long, long)[Capacity];
    private int _count, _finished;
    private FrameTail _tail;

    public TickPhases(FrameRecorder recorder, Ticker ticker)
    {
        _ticker = ticker;
        recorder.Phases = this;
    }

    // Start during paused warmup so setup is outside the measured frames.
    internal void Begin() => _tail = new UnityEngine.GameObject("Recorder").AddComponent<FrameTail>();

    public void Tick()
    {
        if (_count < _samples.Length) _samples[_count++].Regular = Stopwatch.GetTimestamp();
    }

    internal void Late(int tick)
    {
        if (tick > _count) return;
        _samples[tick - 1].Late = Stopwatch.GetTimestamp();
        _tail?.Observe(tick);
    }

    public void StartParallelTick()
    {
        if (_count > 0) _samples[_count - 1].Scheduling = Stopwatch.GetTimestamp();
    }

    // The game exposes only the most recent bucket timer. Never
    // attribute it to an earlier tick when the game catches up.
    internal bool TryFinishFrame()
    {
        if (_finished == _count) return true;
        if (_count != _finished + 1) return false;
        _samples[_finished++].Native = (long)System.Math.Round(_ticker.LengthOfLastTickInSeconds * Stopwatch.Frequency);
        return true;
    }

    internal void Write(int ticks)
    {
        if (_finished != ticks) throw new InvalidDataException("Incomplete singleton sequence");
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "phases.tsv"));
        for (int i = 0; i < ticks; i++)
        {
            var s = _samples[i];
            var tail = _tail.Samples[i];
            if (tail.Late < s.Scheduling || tail.End < tail.Late)
                throw new InvalidDataException("Incomplete tick frame");
            file.WriteLine($"{i + 1}\t{s.Regular}\t{s.Late}\t{s.Scheduling}\t{s.Native}\t{tail.Frame}\t{tail.Late}\t{tail.End}");
        }
    }
}
