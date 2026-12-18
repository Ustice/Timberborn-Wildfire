using System.Diagnostics;
using System.IO;

namespace Wildfire.Research;

// Recorder-only test. Spend a known amount of wall time in the same late
// tick phase as Wildfire. No allocations or logging during the delay.
internal sealed class TickBudget
{
    private readonly (int Target, long Start, long End)[] _samples = new (int, long, long)[288];

    internal void Measure(int tick)
    {
        int index = tick - 1;
        if ((uint)index >= _samples.Length) return;
        // Each group of eight ticks sees every delay. Reverse the next
        // group and rotate the starting delay after each pair of groups.
        int offset = index % 16;
        int slot = offset < 8 ? offset : 15 - offset;
        int target = 2 * ((3 * slot + index / 16) % 8);
        long duration = (Stopwatch.Frequency * target + 999) / 1000;
        long start = Stopwatch.GetTimestamp();
        long end;
        do { end = Stopwatch.GetTimestamp(); } while (end - start < duration);
        _samples[index] = (target, start, end);
    }

    internal void Write()
    {
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "budget.tsv"));
        for (int i = 0; i < _samples.Length; i++)
        {
            var s = _samples[i];
            file.WriteLine($"{i + 1}\t{s.Target}\t{s.Start}\t{s.End}");
        }
    }
}
