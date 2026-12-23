using System.Diagnostics;
using System.Globalization;

namespace Wildfire.Timberborn.Qa;

// Main-thread Update-to-Update wall intervals include native work, rendering waits
// and Wildfire work. They are not GPU timings or isolated simulator timings.
public sealed class TimberbornFrameProfile
{
    public const string Command = "qa-frame-profile";
    private const int Capacity = 120000;
    private double[]? _milliseconds;
    private double? _previous;
    private double _elapsed;
    private int _count;
    private int _seconds;
    private string _state = "idle";
    private int _previousCollections, _collections, _framesWithCollection;
    private double _worstWithCollection, _worstWithoutCollection;

    internal void SampleCurrentFrame()
    {
        if (_state == "capturing") Sample((double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);
    }

    public void Sample(double timestamp)
    {
        if (_state == "capturing") Sample(timestamp, GC.CollectionCount(GC.MaxGeneration));
    }

    internal void Sample(double timestamp, int collections)
    {
        if (_state != "capturing") return;
        if (_previous is not { } previous)
        {
            _previous = timestamp; // Discard the partial frame containing Start.
            _previousCollections = collections;
            return;
        }
        double interval = timestamp - previous;
        if (interval <= 0 || double.IsNaN(interval) || double.IsInfinity(interval))
            throw new InvalidOperationException("Frame profile requires increasing finite timestamps.");
        _previous = timestamp;
        _milliseconds![_count++] = interval * 1000;
        int completedCollections = collections - _previousCollections;
        _previousCollections = collections;
        if (completedCollections > 0)
        {
            _collections += completedCollections;
            _framesWithCollection++;
            _worstWithCollection = Math.Max(_worstWithCollection, interval * 1000);
        }
        else _worstWithoutCollection = Math.Max(_worstWithoutCollection, interval * 1000);
        _elapsed += interval;
        if (_elapsed >= _seconds) _state = "completed";
        else if (_count == Capacity) _state = "capacity_reached";
    }

    public string Execute(string commandText)
    {
        var args = commandText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (args.Length == 3 && args[1] == "start" &&
            int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && seconds is >= 5 and <= 300)
        {
            if (_state == "capturing") throw new InvalidOperationException("A frame profile is already capturing.");
            _milliseconds = new double[Capacity];
            _count = 0; _elapsed = 0; _previous = null; _seconds = seconds; _state = "capturing";
            _collections = 0; _framesWithCollection = 0; _worstWithCollection = 0; _worstWithoutCollection = 0;
        }
        else if (args.Length != 2 || args[1] != "status")
            throw new ArgumentException("Use qa-frame-profile start <5..300 seconds> or qa-frame-profile status.");
        return Describe();
    }

    public void Clear()
    {
        _milliseconds = null; _previous = null; _count = 0; _elapsed = 0; _seconds = 0; _state = "idle";
        _collections = 0; _framesWithCollection = 0; _worstWithCollection = 0; _worstWithoutCollection = 0;
    }

    private string Describe()
    {
        string prefix = FormattableString.Invariant(
            $"profile_state={_state} clock=update_wall_interval target_seconds={_seconds} samples={_count} elapsed_seconds={_elapsed:F6}");
        if (_state == "capturing" || _count == 0) return prefix;
        var sorted = new double[_count];
        Array.Copy(_milliseconds!, sorted, _count);
        Array.Sort(sorted); // Only on requested readback after collection has stopped.
        double Percentile(double p) => sorted[(int)Math.Ceiling(p * _count) - 1];
        return prefix + FormattableString.Invariant(
            $" mean_ms={_elapsed * 1000 / _count:F6} p50_ms={Percentile(.5):F6} p95_ms={Percentile(.95):F6} p99_ms={Percentile(.99):F6} worst_ms={sorted[_count - 1]:F6} over_33ms={sorted.Count(x => x > 1000.0 / 30)} over_50ms={sorted.Count(x => x > 50)} over_100ms={sorted.Count(x => x > 100)} percentile=nearest_rank gc_generation={GC.MaxGeneration} gc_collections={_collections} frames_with_gc={_framesWithCollection} worst_with_gc_ms={_worstWithCollection:F6} worst_without_gc_ms={_worstWithoutCollection:F6}");
    }
}
