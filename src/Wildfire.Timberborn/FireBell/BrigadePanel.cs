namespace Wildfire.Timberborn.FireBell;

internal static class BrigadePanel
{
    internal static string? Closure(bool finished, bool operational, bool hot, bool damaged) =>
        !finished ? "Wildfire.FireBell.Construction" :
        hot ? "Wildfire.FireBell.Hot" :
        damaged ? "Wildfire.FireBell.Damaged" :
        !operational ? "Wildfire.FireBell.Paused" : null;

    // A change of staff can happen while the dispatch survey is paused.
    // Never show an old arrival message next to a vacant post.
    internal static BellStandby CurrentStandby(BellStandby survey, BellStandby? keeperIssue, bool connected)
    {
        if (survey is BellStandby.Error or BellStandby.Unavailable) return survey;
        if (!connected) return BellStandby.Disconnected;
        if (keeperIssue.HasValue) return keeperIssue.Value;
        return survey is BellStandby.NoKeeper or BellStandby.AwaitingKeeper or BellStandby.OffDuty
            ? BellStandby.Rechecking : survey;
    }

    internal static string? BucketMessage(BorrowedDutyPhase phase, bool full) => phase switch
    {
        BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit when !full => "Wildfire.Brigade.Fetch",
        BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication when full => "Wildfire.Brigade.Deliver",
        BorrowedDutyPhase.Returning => full ? "Wildfire.Brigade.ReturnWater" : "Wildfire.Brigade.Return",
        _ => null
    };
}
