using System.Diagnostics;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

public sealed class TimberbornAshFieldSynchronizer
{
    private readonly TimberbornAshFieldService _ashFieldService;
    private readonly ITimberbornFireLogSink _logSink;
    private uint? _lastSyncTick;

    public TimberbornAshFieldSynchronizer(TimberbornAshFieldService ashFieldService)
        : this(ashFieldService, NullTimberbornFireLogSink.Instance) { }

    public TimberbornAshFieldSynchronizer(TimberbornAshFieldService ashFieldService,
        ITimberbornFireLogSink logSink)
    {
        _ashFieldService = ashFieldService ?? throw new ArgumentNullException(nameof(ashFieldService));
        _logSink = logSink;
    }

    public void Sync(TimberbornFireSystem? fireSystem, uint tick, int dayNumber)
    {
        if (_lastSyncTick == tick)
        {
            return;
        }

        long started = Stopwatch.GetTimestamp();
        FireSimStepCoordinator.StationarySequence? sequence = null;
        var settled = fireSystem?.Simulator is TimberbornComputeFireSimulator compute
            ? compute.SettledTransport(tick, out sequence) : default;
#if WILDFIRE_VERIFY_PROJECTION
        if (!settled.IsEmpty && !settled.SequenceEqual(fireSystem!.ReadTransportFields()!.ToArray()))
            throw new InvalidOperationException("Settled ash field differs from current GPU transport.");
#endif
        var fallback = settled.IsEmpty ? fireSystem?.ReadTransportFields() : null;
        if (settled.IsEmpty && fallback is not { Count: > 0 }) return;

        long readAt = Stopwatch.GetTimestamp();
        if (settled.IsEmpty) _ashFieldService.SyncFromTransportFields(tick, fallback!, dayNumber);
        else _ashFieldService.SyncSettledTransport(tick, settled, dayNumber, sequence);
        _lastSyncTick = tick;
        double milliseconds = 1000d / Stopwatch.Frequency;
        _logSink.StepInfo(FormattableString.Invariant(
            $"wildfire_ash_sync_profile tick={tick} settled={!settled.IsEmpty} read_ms={(readAt - started) * milliseconds:F3} model_ms={(Stopwatch.GetTimestamp() - readAt) * milliseconds:F3}"));
    }

    internal void QueueDayDecay(ITimberbornFireChangeQueue system, uint tick, int dayNumber)
    {
        const string source = "ash_day_decay";
        var due = _ashFieldService.PrepareDayDecay(tick, dayNumber);
        if (due.Count == 0) return;
        foreach (var removal in due)
            system.RegisterChange(TimberbornAshFieldService.DecayChange(removal), source, shouldLog: false);
        system.LogRegisteredChanges(source, due.Count);
    }

    public void Clear()
    {
        _lastSyncTick = null;
    }
}
