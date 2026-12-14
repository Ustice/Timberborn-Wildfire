namespace Wildfire.Timberborn.FireBell;

internal enum BellStandby { NoKeeper, Unavailable, Error, Watching, StorageFull, NoParticipation, NoVolunteer, NoApproach, NoStorage, NoShore }

// Read the trips when the panel asks. The half-second search for new offers
// can end before a volunteer has finished walking back to work.
internal readonly record struct BrigadeActivity(int Fetching, int Delivering, int Returning)
{
    internal BrigadeActivity Include(BorrowedDutyPhase phase) => phase switch
    {
        BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit => this with { Fetching = Fetching + 1 },
        BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication => this with { Delivering = Delivering + 1 },
        BorrowedDutyPhase.Returning => this with { Returning = Returning + 1 },
        _ => this
    };

    internal string Message(BellStandby standby, int pending, bool burning)
    {
        if (standby == BellStandby.Error) return "Wildfire.FireBell.Error";
        int total = Fetching + Delivering + Returning;
        if (total == 0)
            return pending > 0 && standby is not (BellStandby.NoKeeper or BellStandby.Unavailable)
                ? "Wildfire.FireBell.Calling" : "Wildfire.FireBell." + standby;
        if (burning && standby == BellStandby.NoVolunteer && Returning == FireBellStation.BrigadeLimit)
            return "Wildfire.FireBell.AllReturning";
        if (total > 1) return "Wildfire.FireBell.Crew";
        if (Returning > 0) return "Wildfire.FireBell.Returning";
        return Fetching > 0 ? "Wildfire.FireBell.Fetching" : "Wildfire.FireBell.Delivering";
    }
}
