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

#if WILDFIRE_TRIP_TIMING || WILDFIRE_SEASON_TIMING
    internal const uint TrialDivisor = 3;
#endif

#if WILDFIRE_SETTLEMENT_DRYING
    internal const int DryingSeconds = (int)TrialDivisor;
#else
    internal const int DryingSeconds = 1;
#endif

    internal static uint HazardTick(uint fireTick, uint interval)
    {
#if WILDFIRE_SEASON_TIMING
        // Only the new-world trial starts both clocks at zero. Its default interval
        // aligns exactly with a slow step. Preserve sample rotation and roll inputs.
        if (interval % TrialDivisor != 0)
            throw new InvalidOperationException("The trial requires aligned ignition opportunities.");
        return checked(fireTick * TrialDivisor);
#else
        return fireTick;
#endif
    }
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
#if WILDFIRE_TRIP_TIMING || WILDFIRE_SEASON_TIMING
        // Private timing studies. Keep the saved phase format and all native
        // actor clocks intact while measuring three times the travel window.
        elapsed = TimeSpan.FromTicks(elapsed.Ticks / NativeFireClock.TrialDivisor);
#endif
        DispatchFireUpdate(new(++_gameUpdateId, elapsed));
    }
}
