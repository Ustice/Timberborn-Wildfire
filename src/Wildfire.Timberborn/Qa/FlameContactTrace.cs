#if WILDFIRE_STAGE_TRACE
using Timberborn.NeedSystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Beavers;

internal sealed partial class BeaverFlameInjuries
{
    // A failed observation invalidates the trial. It cannot cancel a dose or
    // turn a completed native effect into an indeterminate delivery.
    partial void TraceContact(uint tick, FlameContact contact)
    {
        try
        {
            string gear = contact.Insulated ? " insulated=True" : "";
            _log.Info(FormattableString.Invariant($"wildfire_flame_contact tick={tick} id={contact.Resident} wet={contact.Wet}{gear}"));
        }
        catch (Exception error) { ReportTraceFailure(tick, error); }
    }

    partial void TraceInjury(uint tick, Guid id, NeedManager needs)
    {
        try
        {
            float points = needs.GetNeedPoints("Injury");
            _log.Info(FormattableString.Invariant($"wildfire_flame_injury tick={tick} id={id} points={points:R}"));
        }
        catch (Exception error) { ReportTraceFailure(tick, error); }
    }

    private void ReportTraceFailure(uint tick, Exception error)
    {
        try { _log.Warning($"wildfire_flame_trace_failed tick={tick} message={TimberbornLog.FormatToken(error.Message)}"); }
        catch { /* The factory audit also rejects missing records. */ }
    }
}
#endif
