using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Queues a finite sequence of repeated inputs without overwriting unrelated queued changes.</summary>
public sealed class TimberbornSustainedIgnitionScheduler
{
    public const byte IgnitionHeat = 15;
    private readonly ITimberbornFireChangeQueue _changes;
    private readonly ITimberbornFireLogSink _logSink;
    private IgnitionSequence? _active;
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
        var sequence = RepeatSnapshot(ignitionChanges, source);
        _changes.LogRegisteredChanges(source, ignitionChanges.Length);
        return sequence.DurationTicks;
    }

    // The first input is already in the simulator queue. The caller can
    // follow this sequence even if another ignition takes its place.
    internal IgnitionSequence RepeatAfterFirst(FireSimChange change, string source) =>
        RepeatSnapshot(new[] { change }, source);

    private IgnitionSequence RepeatSnapshot(FireSimChange[] snapshot, string source)
    {
        var sequence = new IgnitionSequence(snapshot, DurationTicks);
        _active = sequence.RemainingTicks > 0 ? sequence : null;
        if (_active is not null)
        {
            _logSink.Info(
                "wildfire_timberborn_qa_ignition_heat_peg_started " +
                $"source={source} " +
                $"cell_count={snapshot.Length} " +
                $"requested_dispatch_ticks={sequence.DurationTicks} " +
                $"remaining_dispatch_ticks={sequence.RemainingTicks}");
        }
        return sequence;
    }

    internal void QueueRepeatIfIdle()
    {
        if (_active is not { } sequence || _changes.RegisteredChangeCountSinceLastDispatch > 0) return;
        const string source = "qa_ignition_heat_peg";
        int count = sequence.QueueNext(_changes, source);
        if (sequence.RemainingTicks == 0) Reset();
        _changes.LogRegisteredChanges(source, count);
    }

    internal void Reset() => _active = null;
}

// Queuing is distinct from applying. A failed step can leave the last
// batch pending until the simulator successfully dispatches it.
internal sealed class IgnitionSequence
{
    private readonly FireSimChange[] _changes;
    internal int DurationTicks { get; }
    internal int QueuedTicks { get; private set; } = 1;
    internal int RemainingTicks => DurationTicks - QueuedTicks;

    internal IgnitionSequence(FireSimChange[] changes, int durationTicks)
    {
        _changes = changes;
        DurationTicks = durationTicks;
    }

    internal int QueueNext(ITimberbornFireChangeQueue queue, string source)
    {
        foreach (var change in _changes) queue.RegisterChange(change, source, shouldLog: false);
        QueuedTicks++;
        return _changes.Length;
    }
}
