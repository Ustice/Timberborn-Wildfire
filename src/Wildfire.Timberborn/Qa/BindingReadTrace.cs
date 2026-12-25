#if WILDFIRE_STEP_MESSAGES
using System.Diagnostics;

namespace Wildfire.Timberborn.Runtime;

// One measurement for the two managed ranges and the live checks on the
// caller. A queued task can run on the caller during the join.
internal struct BindingReadTrace
{
    private int _caller, _inspected;
    private long _started, _liveStarted, _liveEnded, _ended;
    private RangeClock _left, _right;

    internal void Begin()
    {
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

    // One writer per range. The caller reads both after the joins.
    internal void BeginRange(int start)
    {
        if (start == 0) _left.Begin();
        else _right.Begin();
    }

    internal void EndRange(int start)
    {
        if (start == 0) _left.End();
        else _right.End();
    }

    internal readonly string Describe(double ms)
    {
        long longer = Math.Max(_left.Duration, _right.Duration);
        return FormattableString.Invariant($"plant_parallel={_inspected} plant_worker_ms={longer * ms:F3} ") +
            FormattableString.Invariant($"native_bindings_ms={(_ended - _started) * ms:F3} native_live_ms={(_liveEnded - _liveStarted) * ms:F3} native_join_tail_ms={(_ended - _liveEnded) * ms:F3} ") +
            $"native_left={_left.Describe(_started, _caller, ms)} native_right={_right.Describe(_started, _caller, ms)} ";
    }

    private struct RangeClock
    {
        private long _start, _end;
        private int _thread;
        internal readonly long Duration => _end - _start;

        internal void Begin()
        {
            _thread = Environment.CurrentManagedThreadId;
            _start = Stopwatch.GetTimestamp();
        }

        internal void End() => _end = Stopwatch.GetTimestamp();

        internal readonly string Describe(long origin, int caller, double ms)
        {
            if (_thread == 0) return "-";
            string role = _thread == caller ? "caller" : "worker";
            return FormattableString.Invariant($"{(_start - origin) * ms:F3},{(_end - origin) * ms:F3},{role}");
        }
    }
}
#endif
