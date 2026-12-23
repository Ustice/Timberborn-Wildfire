using System.Diagnostics;
using System.Globalization;

namespace Wildfire.Timberborn.Qa;

// Main-thread Update-to-Update wall intervals include native work, rendering waits
// and Wildfire work. They are not GPU timings or isolated simulator timings.
public sealed class TimberbornFrameProfile
{
    public const string Command = "qa-frame-profile";
    private const string Idle = "profile_state=idle clock=update_wall_interval target_seconds=0 samples=0 elapsed_seconds=0.000000";
    private Capture? _capture;
    private string _lastReport = Idle;

    internal void SampleCurrentFrame()
    {
        if (_capture is { Running: true })
            Sample((double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);
    }

    public void Sample(double timestamp)
    {
        if (_capture is { Running: true } capture)
            capture.Add(timestamp, GC.CollectionCount(GC.MaxGeneration));
    }

    internal void Sample(double timestamp, int collections)
    {
        if (_capture is { Running: true } capture) capture.Add(timestamp, collections);
    }

    public string Execute(string commandText)
    {
        var args = commandText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (args.Length == 3 && args[1] == "start" &&
            int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && seconds is >= 5 and <= 300)
        {
            if (_capture is { Running: true }) throw new InvalidOperationException("A frame profile is already capturing.");
            _capture = new Capture(seconds);
        }
        else if (args.Length != 2 || args[1] != "status")
        {
            throw new ArgumentException("Use qa-frame-profile start <5..300 seconds> or qa-frame-profile status.");
        }

        if (_capture is null) return _lastReport;
        if (_capture.Running) return _capture.Progress();

        // Only the first read after capture pays for sorting. Retain the report
        // instead of keeping a large buffer alive until the settlement closes.
        _lastReport = _capture.Finish();
        _capture = null;
        return _lastReport;
    }

    public void Clear()
    {
        _capture = null;
        _lastReport = Idle;
    }

    private sealed class Capture
    {
        private readonly int _seconds;
        private readonly double[] _milliseconds = new double[120_000];
        private double? _previous;
        private double _elapsed;
        private int _count;
        private int _previousCollections, _collections, _framesWithCollection;
        private double _worstWithCollection, _worstWithoutCollection;

        internal Capture(int seconds) => _seconds = seconds;

        internal bool Running => _elapsed < _seconds && _count < _milliseconds.Length;

        internal void Add(double timestamp, int collections)
        {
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
            _elapsed += interval;
            double milliseconds = interval * 1000;
            _milliseconds[_count++] = milliseconds;
            int completed = collections - _previousCollections;
            _previousCollections = collections;
            if (completed > 0)
            {
                _collections += completed;
                _framesWithCollection++;
                _worstWithCollection = Math.Max(_worstWithCollection, milliseconds);
            }
            else
            {
                _worstWithoutCollection = Math.Max(_worstWithoutCollection, milliseconds);
            }
        }

        internal string Progress()
        {
            string state = Running ? "capturing" : _elapsed >= _seconds ? "completed" : "capacity_reached";
            return FormattableString.Invariant(
                $"profile_state={state} clock=update_wall_interval target_seconds={_seconds} samples={_count} elapsed_seconds={_elapsed:F6}");
        }

        internal string Finish()
        {
            Array.Sort(_milliseconds, 0, _count);
            double Percentile(double p) => _milliseconds[(int)Math.Ceiling(p * _count) - 1];
            int over33 = 0, over50 = 0, over100 = 0;
            for (int i = 0; i < _count; i++)
            {
                double ms = _milliseconds[i];
                if (ms > 1000.0 / 30) over33++;
                if (ms > 50) over50++;
                if (ms > 100) over100++;
            }

            return Progress() + FormattableString.Invariant(
                $" mean_ms={_elapsed * 1000 / _count:F6} p50_ms={Percentile(.5):F6} p95_ms={Percentile(.95):F6} p99_ms={Percentile(.99):F6} worst_ms={_milliseconds[_count - 1]:F6}") +
                FormattableString.Invariant($" over_33ms={over33} over_50ms={over50} over_100ms={over100} percentile=nearest_rank") +
                FormattableString.Invariant($" gc_generation={GC.MaxGeneration} gc_collections={_collections} frames_with_gc={_framesWithCollection}") +
                FormattableString.Invariant($" worst_with_gc_ms={_worstWithCollection:F6} worst_without_gc_ms={_worstWithoutCollection:F6}");
        }
    }
}
