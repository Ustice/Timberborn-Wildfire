using System.Diagnostics;
using System.IO;
using Timberborn.TickSystem;

namespace Wildfire.Research;

// Observe two points in the singleton order around the recorder's late tick.
// StartParallelTick schedules no work. Read the native bucket timer only
// after the game has returned from Ticker.Update.
public sealed class TickPhases : ITickableSingleton, IParallelTickableSingleton
{
    private readonly Ticker _ticker;
    private readonly (long Regular, long Late, long Scheduling, long Native)[] _samples =
        new (long, long, long, long)[288];
    private int _count, _finished;

    public TickPhases(FrameRecorder recorder, Ticker ticker)
    {
        _ticker = ticker;
        recorder.Phases = this;
    }

    public void Tick()
    {
        if (_count < _samples.Length) _samples[_count++].Regular = Stopwatch.GetTimestamp();
    }

    internal void Late(int tick)
    {
        if (tick <= _count) _samples[tick - 1].Late = Stopwatch.GetTimestamp();
    }

    public void StartParallelTick()
    {
        if (_count > 0) _samples[_count - 1].Scheduling = Stopwatch.GetTimestamp();
    }

    internal void FinishFrame()
    {
        if (_finished == _count) return;
        if (_count != _finished + 1) throw new InvalidDataException("Multiple native ticks in one update");
        _samples[_finished++].Native = (long)System.Math.Round(_ticker.LengthOfLastTickInSeconds * Stopwatch.Frequency);
    }

    internal void Write(int ticks)
    {
        if (_finished != ticks) throw new InvalidDataException("Incomplete singleton sequence");
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "phases.tsv"));
        for (int i = 0; i < ticks; i++)
        {
            var s = _samples[i];
            file.WriteLine($"{i + 1}\t{s.Regular}\t{s.Late}\t{s.Scheduling}\t{s.Native}");
        }
    }
}
