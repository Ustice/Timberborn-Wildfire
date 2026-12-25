using System.Diagnostics;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

// Release builds omit the calls, including the clock reads. The quiet
// recorder needs only the dispatch interval and never formats a message.
internal struct TimberbornStepProfile
{
    private long _started;
#if WILDFIRE_STEP_MESSAGES
    private long _prepared;
#endif
    private long _dispatchStarted;
    private double _dispatchMs;

    [Conditional("WILDFIRE_STEP_MESSAGES")]
    internal void StartPreparation() => _started = Stopwatch.GetTimestamp();

    [Conditional("WILDFIRE_STEP_MESSAGES"), Conditional("WILDFIRE_QUIET_TRACE")]
    internal void StartDispatch(ITimberbornFireLogSink log, int pending)
    {
#if WILDFIRE_STEP_MESSAGES
        _prepared = Stopwatch.GetTimestamp();
        log.Info($"wildfire_timberborn_dispatch_started pending_changes={pending}");
#endif
        _dispatchStarted = Stopwatch.GetTimestamp();
    }

    [Conditional("WILDFIRE_STEP_MESSAGES"), Conditional("WILDFIRE_QUIET_TRACE")]
    internal void EndDispatch() => _dispatchMs = Milliseconds(Stopwatch.GetTimestamp() - _dispatchStarted);

    [Conditional("WILDFIRE_STEP_MESSAGES"), Conditional("WILDFIRE_QUIET_TRACE")]
    internal void EndDelivery(ITimberbornFireLogSink log, GpuFireStepResult result)
    {
#if WILDFIRE_QUIET_TRACE
        QuietDispatchTrace.Active?.Measure(result.Tick, _dispatchMs);
#elif WILDFIRE_STEP_MESSAGES
        double prepareMs = Milliseconds(_prepared - _started);
        double deliveryMs = Milliseconds(Stopwatch.GetTimestamp() - _prepared) - _dispatchMs;
        log.Info(FormattableString.Invariant(
            $"wildfire_timberborn_step_profile tick={result.Tick} prepare_ms={prepareMs:F3} dispatch_ms={_dispatchMs:F3} delivery_ms={deliveryMs:F3}"));
        log.Info(FormattableString.Invariant(
            $"wildfire_timberborn_dispatch_completed tick={result.Tick} delta_count={result.Deltas.Count} elapsed_ms={_dispatchMs:F3}"));
#endif
    }

    private static double Milliseconds(long ticks) => ticks * (1000d / Stopwatch.Frequency);
}
