using System.Diagnostics;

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
        if (fireSystem?.ReadTransportFields() is not { Count: > 0 } transportFields)
        {
            return;
        }

        long readAt = Stopwatch.GetTimestamp();
        _ashFieldService.SyncFromTransportFields(tick, transportFields, dayNumber);
        _lastSyncTick = tick;
        double milliseconds = 1000d / Stopwatch.Frequency;
        _logSink.Info(FormattableString.Invariant(
            $"wildfire_ash_sync_profile tick={tick} read_ms={(readAt - started) * milliseconds:F3} model_ms={(Stopwatch.GetTimestamp() - readAt) * milliseconds:F3}"));
    }

    public void Clear()
    {
        _lastSyncTick = null;
    }
}
