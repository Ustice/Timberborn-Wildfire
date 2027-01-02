using System;
using System.Diagnostics;
using System.IO;

namespace Wildfire.Research;

// Recorder-only test. Spend a known amount of wall time in the same late
// tick phase as Wildfire. No allocations or logging during the delay.
internal sealed class TickBudget
{
    private readonly string _mode = File.ReadAllText(Path.Combine(GroveDrill.Directory, "tick-budget"));
    private readonly (int Tick, int Target, long Start, long End)[] _samples = new (int, int, long, long)[288 * 7];
    private int _tick, _remaining, _count;
    private bool _started;

    internal void Measure(int tick)
    {
        // Never postpone a real tick or combine unfinished slices. The
        // analysis rejects incomplete groups if the frame rate falls too low.
        if (tick > 288) return;
        _tick = tick;
        _started = true;
        // Each group of eight ticks sees every delay. Reverse the next
        // group and rotate the starting delay after each pair of groups.
        int index = tick - 1;
        int offset = index % 16;
        int slot = offset < 8 ? offset : 15 - offset;
        _remaining = 2 * ((3 * slot + index / 16) % 8);
        // The mirrored slots have the same cost. Give one to each mode,
        // reversing their order for that cost in the next block.
        bool splitFirst = ((index / 16 + _remaining / 4) & 1) != 0;
        bool spread = _mode == "spread" || (_mode == "budget-pairs" && (offset < 8) == splitFirst);
        // Keep speed changes and the end of the trace identical.
        Spend(spread && tick % 96 != 0 ? Math.Min(2, _remaining) : _remaining);
    }

    internal void Continue()
    {
        if (!_started && _remaining > 0) Spend(2);
        _started = false;
    }

    private void Spend(int target)
    {
        long duration = (Stopwatch.Frequency * target + 999) / 1000;
        long start = Stopwatch.GetTimestamp();
        long end;
        do { end = Stopwatch.GetTimestamp(); } while (end - start < duration);
        _samples[_count++] = (_tick, target, start, end);
        _remaining -= target;
    }

    internal void Write()
    {
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "budget.tsv"));
        for (int i = 0; i < _count; i++)
        {
            var s = _samples[i];
            file.WriteLine($"{s.Tick}\t{s.Target}\t{s.Start}\t{s.End}");
        }
    }
}
