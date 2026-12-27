using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

public enum BorrowedDutyPhase { Idle, Outbound, AtPoint, Returning, FetchingWater, AwaitingCredit, ApproachingFire, AwaitingApplication }

/// <summary>Actor phases and elapsed deadline; native inventory remains the only carried quantity.</summary>
public sealed class BorrowedDutyProgress
{
    public BorrowedDutyPhase Phase { get; private set; }
    public float Hours { get; private set; }
    public bool CancellationRequested { get; private set; }

    // All legs share one deadline, including a volunteer's empty walk home.
    internal bool TimedOut => Hours >= 2;
    internal bool BeforePickup => Phase is BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit;
    internal static bool IsDeliveryPhase(BorrowedDutyPhase phase) => phase is
        BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit or
        BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication;

    internal FireWalkMode WalkMode() => Phase switch
    {
        BorrowedDutyPhase.Outbound or BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.ApproachingFire => FireWalkMode.Outbound,
        BorrowedDutyPhase.Returning => FireWalkMode.Escape,
        _ => FireWalkMode.Ignore
    };

    public void Begin() => Start(BorrowedDutyPhase.Outbound);
    public void BeginWater() => Start(BorrowedDutyPhase.FetchingWater);
    internal void BeginRecovery() => Start(BorrowedDutyPhase.Returning);

    private void Start(BorrowedDutyPhase phase)
    {
        Phase = phase;
        Hours = 0;
        CancellationRequested = false;
    }

    public void Arrive(bool physicallyPresent)
    {
        if (Phase != BorrowedDutyPhase.Outbound || !physicallyPresent) throw new InvalidOperationException("Borrowed duty requires physical arrival.");
        Phase = BorrowedDutyPhase.AtPoint;
    }
    public void ArriveSource(bool physicallyPresent) => Transition(BorrowedDutyPhase.FetchingWater, BorrowedDutyPhase.AwaitingCredit, physicallyPresent);
    public void Loaded() => Transition(BorrowedDutyPhase.AwaitingCredit, BorrowedDutyPhase.ApproachingFire);
    public void ArriveFire(bool physicallyPresent) => Transition(BorrowedDutyPhase.ApproachingFire, BorrowedDutyPhase.AwaitingApplication, physicallyPresent);
    public void Applied() => Transition(BorrowedDutyPhase.AwaitingApplication, BorrowedDutyPhase.Returning);
    private void Transition(BorrowedDutyPhase expected, BorrowedDutyPhase next, bool permitted = true)
    {
        if (Phase != expected || !permitted) throw new InvalidOperationException("Borrowed water phase or physical arrival changed.");
        Phase = next;
    }
    public void Advance(float hours)
    {
        if (!float.IsFinite(hours) || hours < 0) throw new ArgumentOutOfRangeException(nameof(hours));
        Hours += hours;
    }
    public void RequestCancel() => CancellationRequested = true;
    public void Return() => Phase = BorrowedDutyPhase.Returning;
    public void Finish() => Phase = BorrowedDutyPhase.Idle;
    public void Restore(int phase, float hours, bool cancel)
    {
        if (!Enum.IsDefined(typeof(BorrowedDutyPhase), phase) || !float.IsFinite(hours) || hours < 0)
            throw new InvalidOperationException("Invalid borrowed duty save state.");
        Phase = (BorrowedDutyPhase)phase; Hours = hours; CancellationRequested = cancel;
    }
}

public readonly record struct BorrowedDutyEligibility(bool EmployedAtDonor, bool SameDistrict,
    bool DuringWorkHours, bool RefusesWork, bool CriticalNeed, bool Mortal, bool CarriesGoods,
    bool HasReservation, bool HoldsResponseWater, bool HasRunningExecutor, bool ResourceStateUnsafe)
{
    // Ordinary work may finish before the workplace decides again. A worker
    // who cannot answer the bell must not hold the workplace's only offer.
    internal bool CanReceiveOffer => EmployedAtDonor && SameDistrict && DuringWorkHours &&
        !RefusesWork && !CriticalNeed && !Mortal && !HoldsResponseWater && !ResourceStateUnsafe;
    public bool CanJoin => CanReceiveOffer && !CarriesGoods && !HasReservation && !HasRunningExecutor;
}
