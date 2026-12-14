using System.Diagnostics;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
    // Only active inside one synchronous runtime dispatch. Capture all counters before
    // formatting so the trace itself doesn't become part of the next stage.
#if WILDFIRE_STAGE_TRACE
    private readonly List<(string Name, long Time)> _stageSamples = new(20);
#endif

    [Conditional("WILDFIRE_STAGE_TRACE")]
    internal void StartStageTrace()
    {
#if WILDFIRE_STAGE_TRACE
        _stageSamples.Clear();
        _stageSamples.Add(("start", Stopwatch.GetTimestamp()));
#endif
    }

    [Conditional("WILDFIRE_STAGE_TRACE")]
    internal void MarkStage(string name)
    {
#if WILDFIRE_STAGE_TRACE
        if (_stageSamples.Count != 0)
            _stageSamples.Add((name, Stopwatch.GetTimestamp()));
#endif
    }

    [Conditional("WILDFIRE_STAGE_TRACE")]
    internal void FinishStageTrace(uint? tick, ITimberbornFireLogSink log)
    {
#if WILDFIRE_STAGE_TRACE
        MarkStage("closure");
        if (tick.HasValue)
        {
            var text = new System.Text.StringBuilder($"wildfire_stage_cost tick={tick}");
            for (int i = 1; i < _stageSamples.Count; i++)
            {
                var previous = _stageSamples[i - 1];
                var current = _stageSamples[i];
                text.Append($" {current.Name}_us={(current.Time - previous.Time) * 1000000 / Stopwatch.Frequency}");
            }
            log.Info(text.ToString());
        }
        _stageSamples.Clear();
#endif
    }
}
