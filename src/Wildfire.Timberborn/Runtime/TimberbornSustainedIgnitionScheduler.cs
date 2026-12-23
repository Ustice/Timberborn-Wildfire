using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Queues a finite sequence of repeated inputs without overwriting unrelated queued changes.</summary>
public sealed class TimberbornSustainedIgnitionScheduler
{
    public const byte IgnitionHeat = 15;
    private readonly ITimberbornFireChangeQueue _changes;
    private readonly ITimberbornFireLogSink _logSink;
    private FireSimChange[] _changesToRepeat = Array.Empty<FireSimChange>();
    private int _remainingDispatchTicks;
    private string _source = "placeholder";
    public int DurationTicks { get; internal set; } = 12;

    internal TimberbornSustainedIgnitionScheduler(ITimberbornFireChangeQueue changes, ITimberbornFireLogSink logSink)
    {
        _changes = changes;
        _logSink = logSink;
    }

    public int Queue(IEnumerable<FireSimChange> changes, string source)
    {
        FireSimChange[] ignitionChanges = (changes ?? throw new ArgumentNullException(nameof(changes))).ToArray();
        if (ignitionChanges.Length == 0)
        {
            return 0;
        }

        // Reject a malformed batch before enqueueing even its valid prefix.
        foreach (var change in ignitionChanges) FireSimGpuProtocol.ValidateIgnition(change);
        foreach (var change in ignitionChanges) _changes.RegisterChange(change, source, shouldLog: false);
        RepeatSnapshot(ignitionChanges, source);
        _changes.LogRegisteredChanges(source, ignitionChanges.Length);
        return DurationTicks;
    }

    // QA may have already queued the first application.
    internal void Start(FireSimChange[] changes, string source) => RepeatSnapshot(changes.ToArray(), source);

    private void RepeatSnapshot(FireSimChange[] snapshot, string source)
    {
        _changesToRepeat = snapshot;
        _source = source;
        int requestedTicks = DurationTicks;
        _remainingDispatchTicks = Math.Max(0, requestedTicks - 1);
        if (_remainingDispatchTicks > 0)
        {
            _logSink.Info(
                "wildfire_timberborn_qa_ignition_heat_peg_started " +
                $"source={source} " +
                $"cell_count={_changesToRepeat.Length} " +
                $"requested_dispatch_ticks={requestedTicks} " +
                $"remaining_dispatch_ticks={_remainingDispatchTicks}");
        }
    }

    internal string? QueueRepeatIfIdle()
    {
        if (_remainingDispatchTicks <= 0 || _changesToRepeat.Length == 0)
        {
            return null;
        }

        if (_changes.RegisteredChangeCountSinceLastDispatch > 0)
        {
            return null;
        }

        foreach (var change in _changesToRepeat)
            _changes.RegisterChange(change, "qa_ignition_heat_peg", shouldLog: false);
        string source = _source;

        _remainingDispatchTicks--;
        _changes.LogRegisteredChanges("qa_ignition_heat_peg", _changesToRepeat.Length);
        if (_remainingDispatchTicks == 0)
        {
            Reset();
        }

        return source;
    }

    internal void Reset()
    {
        _changesToRepeat = Array.Empty<FireSimChange>();
        _remainingDispatchTicks = 0;
        _source = "placeholder";
    }

}
