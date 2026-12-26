using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireResponse;

public enum WardenPhase { Idle, Fetching, Approaching, Applying, AwaitingApplication, Returning, Retargeting }

internal enum WardenWalk { None, PlanReturn, Restart }

/// <summary>Explicit arrival and delivery states prevent a stopped native walk from becoming a spray.</summary>
public sealed class WardenSortie
{
    private WardenWalk _pendingWalk;

    public WardenPhase Phase { get; private set; }
    public float HoursInPhase { get; private set; }
    public bool AwaitingApplication => Phase == WardenPhase.AwaitingApplication;

    internal bool TimedOut => HoursInPhase > 2;
    internal bool IsAiming => Phase is WardenPhase.Applying or WardenPhase.AwaitingApplication;
    internal bool NeedsFireTarget => Phase is WardenPhase.Fetching or WardenPhase.Approaching || IsAiming;

    internal FireWalkMode WalkMode() => Phase switch
    {
        WardenPhase.Fetching or WardenPhase.Approaching => FireWalkMode.Outbound,
        WardenPhase.Returning => FireWalkMode.Escape,
        _ => FireWalkMode.Ignore
    };

    public void Begin(bool alreadyLoaded) => Set(alreadyLoaded ? WardenPhase.Approaching : WardenPhase.Fetching);

    public void Filled() => Set(WardenPhase.Approaching);

    public void Arrived(bool physicallyAtApproach)
    {
        if (Phase != WardenPhase.Approaching) return;
        Set(physicallyAtApproach ? WardenPhase.Applying : WardenPhase.Returning);
    }

    public void Advance(float hours)
    {
        HoursInPhase += Math.Max(0, hours);
        if (Phase == WardenPhase.Applying && HoursInPhase >= .05f)
            Set(WardenPhase.AwaitingApplication, _pendingWalk);
    }

    public void Cancel()
    {
        // A changed route is still the same return trip.
        float elapsed = Phase == WardenPhase.Returning ? HoursInPhase : 0;
        Set(WardenPhase.Returning, WardenWalk.Restart, elapsed);
    }

    public void Applied(bool foam = false)
    {
        if (Phase != WardenPhase.AwaitingApplication) throw new InvalidOperationException("Warden has no pending application.");
        Resume(foam ? WardenPhase.Retargeting : WardenPhase.Returning, 0);
    }

    public void Finish() => Set(WardenPhase.Idle);

    public void Restore(int phase, float hours)
    {
        if (!Enum.IsDefined(typeof(WardenPhase), phase) || !float.IsFinite(hours) || hours < 0)
            throw new InvalidOperationException("Invalid saved warden sortie.");
        Resume((WardenPhase)phase, hours);
    }

    // A save or a paid spray leaves no usable walk. The next owned tick
    // plans a return from the current access or stops the old native path.
    private void Resume(WardenPhase phase, float hours)
    {
        var walk = phase switch
        {
            WardenPhase.Idle => WardenWalk.None,
            WardenPhase.Returning => WardenWalk.PlanReturn,
            _ => WardenWalk.Restart
        };
        Set(phase, walk, hours);
    }

    internal WardenWalk TakePendingWalk()
    {
        var walk = _pendingWalk;
        _pendingWalk = WardenWalk.None;
        return walk;
    }

    private void Set(WardenPhase phase, WardenWalk walk = WardenWalk.None, float hours = 0)
    {
        Phase = phase;
        HoursInPhase = hours;
        _pendingWalk = walk;
    }
}
