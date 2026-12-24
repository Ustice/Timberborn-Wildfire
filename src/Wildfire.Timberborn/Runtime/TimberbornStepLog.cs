using System.Diagnostics;
using System.Globalization;

namespace Wildfire.Timberborn.Runtime;

internal static class TimberbornStepLog
{
    // Skip even argument evaluation in the quiet build. Calls must contain
    // diagnostics only. Keep events, warnings and failures on the regular sink.
    [Conditional("WILDFIRE_STEP_MESSAGES")]
    internal static void StepInfo(this ITimberbornFireLogSink sink, string message) => sink.Info(message);

#if WILDFIRE_STEP_MESSAGES
    internal static bool Enabled => true;
#else
    internal static bool Enabled => false;
#endif
}

// Only for StepInfo. Each sample is a constant when the compiler omits
// those calls. The quiet frame recorder has its own dispatch interval.
internal static class StepClock
{
#if WILDFIRE_STEP_MESSAGES
    internal static long Now => Stopwatch.GetTimestamp();
#else
    internal const long Now = 0;
#endif

    internal static string FormatMs(long start, long end) =>
        ((end - start) * (1000d / Stopwatch.Frequency)).ToString("F3", CultureInfo.InvariantCulture);
}
