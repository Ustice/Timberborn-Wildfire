using Timberborn.TickSystem;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Native time advances once per settled game tick, independently of rendering.</summary>
public sealed class NativeFireClock : ITickableSingleton, ILateTickable
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly ITickService _time;

    public NativeFireClock(TimberbornFireRuntime runtime, ITickService time)
    {
        _runtime = runtime;
        _time = time;
    }

    public void Tick() => _runtime.OnNativeTick(_time.TickIntervalInSeconds);
}

public sealed partial class TimberbornFireRuntime
{
    private int? _savedFirePhase;

    internal void OnNativeTick(float seconds)
    {
        if (_resources.IsIndeterminate || InitializationState != TimberbornRuntimeInitializationState.Ready ||
            _dispatcher is null) return;
        if (_ownedSession is null)
        {
            _nativeBoundaryUpdates.Flush(DispatchFireUpdate);
            return;
        }

        // The game supplies 0.6s on the stock profile. Round float noise once at
        // the host boundary so five such native ticks are exactly three seconds.
        var elapsed = TimeSpan.FromTicks(checked((long)Math.Round((double)seconds * TimeSpan.TicksPerSecond)));
#if WILDFIRE_TRIP_TIMING
        // Private district study. Keep the saved phase format and all native
        // actor clocks intact while measuring three times the travel window.
        elapsed = TimeSpan.FromTicks(elapsed.Ticks / 3);
#endif
        DispatchFireUpdate(new(++_gameUpdateId, elapsed));
    }
}
