namespace Wildfire.Timberborn.Runtime;

internal static class TimberbornStepLog
{
    // Skip even argument evaluation in the quiet build. Calls must contain
    // diagnostics only. Keep events, warnings and failures on the regular sink.
    [System.Diagnostics.Conditional("WILDFIRE_STEP_MESSAGES")]
    internal static void StepInfo(this ITimberbornFireLogSink sink, string message) => sink.Info(message);

#if WILDFIRE_STEP_MESSAGES
    internal static bool Enabled => true;
#else
    internal static bool Enabled => false;
#endif
}
