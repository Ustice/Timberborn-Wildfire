using System.Diagnostics;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
    // Only active inside one synchronous runtime dispatch. Capture all counters before
    // formatting so the trace itself doesn't become part of the next stage.
#if WILDFIRE_STAGE_TRACE
    private readonly List<(string Name, long Time, long Heap)> _stageSamples = new(20);
#endif

    [Conditional("WILDFIRE_STAGE_TRACE")]
    internal void StartStageTrace()
    {
#if WILDFIRE_STAGE_TRACE
        _stageSamples.Clear();
        RecordStage("start");
#endif
    }

    [Conditional("WILDFIRE_STAGE_TRACE")]
    internal void MarkStage(string name)
    {
#if WILDFIRE_STAGE_TRACE
        if (_stageSamples.Count != 0)
            RecordStage(name);
#endif
    }

#if WILDFIRE_STAGE_TRACE
    // Process-wide heap estimate. Never request a collection. Deltas can be
    // negative and must not be interpreted as a count of thread allocations.
    private void RecordStage(string name) =>
        _stageSamples.Add((name, Stopwatch.GetTimestamp(), GC.GetTotalMemory(false)));
#endif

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
                text.Append($" {current.Name}_heap={current.Heap - previous.Heap}");
            }
            log.Info(text.ToString());
        }
        _stageSamples.Clear();
#endif
    }
}
