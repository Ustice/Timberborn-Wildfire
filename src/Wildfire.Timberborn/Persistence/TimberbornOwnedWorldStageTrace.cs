using System.Diagnostics;
using Wildfire.Core;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
#if WILDFIRE_STAGE_TRACE || WILDFIRE_VERIFY_PROJECTION
    // Count planned static material changes. Dynamic wetness and actual water
    // volume have separate representations and do not count as a handoff.
    private string MaterialProfile(FireSimSnapshot snapshot, FireSimMaterialHandoffBatch? batch, bool unchanged)
    {
        int prefix = !unchanged && Simulator is TimberbornComputeFireSimulator compute
            ? compute.BaselineScan.AvailablePrefix(snapshot) : 0;
        int enter = 0, leave = 0, taint = 0, other = 0, owners = 0;
        if (batch is not null)
        foreach (var request in batch.Requests)
        {
            if (request.Expected.IsOwned || request.Incoming.IsOwned) { owners++; continue; }
            var prior = (WildfireMaterialClass)(snapshot.CompanionFields[request.CellIndex] & 255u);
            var next = (WildfireMaterialClass)(request.CompanionMaterial & 255u);
            bool before = prior is WildfireMaterialClass.Water or WildfireMaterialClass.Badwater;
            bool after = next is WildfireMaterialClass.Water or WildfireMaterialClass.Badwater;
            if (before != after)
            {
                if (after) enter++;
                else leave++;
            }
            else if (before && prior != next) taint++;
            else other++;
        }
        var scan = "";
#if WILDFIRE_STAGE_TRACE
        if (Simulator is TimberbornComputeFireSimulator measured)
            scan = FormattableString.Invariant($" frame_scan_cells={measured.BaselineScan.CheckedCells} frame_scan_ms={measured.ScanMilliseconds:F3}");
#endif
        return FormattableString.Invariant($"{scan} scan_prefix={prefix} water_enter={enter} water_leave={leave} water_class_changed={taint} other_baseline={other} owner_requests={owners}");
    }
#endif

    // Only active inside one synchronous runtime dispatch. Capture all counters before
    // formatting so the trace itself doesn't become part of the next stage.
#if WILDFIRE_STAGE_TRACE
    private readonly List<(string Name, long Time, long Heap)> _stageSamples = new(24);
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
    // Keep the same columns on serial and parallel rebuilds without
    // charging an extra clock read to work that never ran.
    private void SkipStage(string name)
    {
        if (_stageSamples.Count == 0) return;
        var sample = _stageSamples[^1];
        sample.Name = name;
        _stageSamples.Add(sample);
    }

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
