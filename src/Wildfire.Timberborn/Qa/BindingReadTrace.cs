#if WILDFIRE_STEP_MESSAGES
using System.Diagnostics;

namespace Wildfire.Timberborn.Runtime;

// One measurement for the managed ranges and the live checks on the
// caller. A queued task can run on the caller during the join.
internal struct BindingReadTrace
{
    private int _caller, _inspected, _count;
    private long _started, _liveStarted, _liveEnded, _ended;
    private RangeClock _left, _middle, _right;

    internal void Begin(int count)
    {
        _count = count;
        _caller = Environment.CurrentManagedThreadId;
        _started = Stopwatch.GetTimestamp();
    }

    internal void BeginLive() => _liveStarted = Stopwatch.GetTimestamp();
    internal void EndLive() => _liveEnded = Stopwatch.GetTimestamp();

    internal void End(int inspected)
    {
        _ended = Stopwatch.GetTimestamp();
        _inspected = inspected;
    }

    // One writer per range. The caller reads them after the joins.
    internal void BeginRange(int start, int end)
    {
        if (start == 0) _left.Begin();
        else if (end == _count) _right.Begin();
        else _middle.Begin();
    }

    internal void EndRange(int start, int end)
    {
        if (start == 0) _left.End();
        else if (end == _count) _right.End();
        else _middle.End();
    }

    internal readonly string Describe(double ms)
    {
        long longest = Math.Max(_middle.Duration, Math.Max(_left.Duration, _right.Duration));
        string middle = _middle.Recorded ? $"native_middle={_middle.Describe(_started, _caller, ms)} " : "";
        return FormattableString.Invariant($"plant_parallel={_inspected} plant_worker_ms={longest * ms:F3} ") +
            FormattableString.Invariant($"native_bindings_ms={(_ended - _started) * ms:F3} native_live_ms={(_liveEnded - _liveStarted) * ms:F3} native_join_tail_ms={(_ended - _liveEnded) * ms:F3} ") +
            $"native_left={_left.Describe(_started, _caller, ms)} native_right={_right.Describe(_started, _caller, ms)} " + middle;
    }

    private struct RangeClock
    {
        private long _start, _end;
        private int _thread;
        internal readonly bool Recorded => _thread != 0;
        internal readonly long Duration => _end - _start;

        internal void Begin()
        {
            _thread = Environment.CurrentManagedThreadId;
            _start = Stopwatch.GetTimestamp();
        }

        internal void End() => _end = Stopwatch.GetTimestamp();

        internal readonly string Describe(long origin, int caller, double ms)
        {
            if (!Recorded) return "-";
            string role = _thread == caller ? "caller" : "worker";
            return FormattableString.Invariant($"{(_start - origin) * ms:F3},{(_end - origin) * ms:F3},{role}");
        }
    }
}
#endif
