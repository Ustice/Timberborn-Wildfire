namespace Wildfire.Timberborn.FireBell;

// Higher values take precedence when inspecting one of several runners.
internal enum BucketDuty { None, Holding, Return, ReturnWater, Fetch, Deliver }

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

    internal static BucketDuty Duty(BorrowedDutyPhase phase, int? water) => (phase, water) switch
    {
        (BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit, 0) => BucketDuty.Fetch,
        (BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication, 1) => BucketDuty.Deliver,
        (BorrowedDutyPhase.Returning, 1) => BucketDuty.ReturnWater,
        (BorrowedDutyPhase.Returning, 0) => BucketDuty.Return,
        _ => BucketDuty.None
    };

    internal static bool Full(this BucketDuty duty) =>
        duty is BucketDuty.Deliver or BucketDuty.ReturnWater or BucketDuty.Holding;

    internal static string? Message(this BucketDuty duty) => duty switch
    {
        BucketDuty.Holding => "Wildfire.Brigade.Holding",
        BucketDuty.Fetch => "Wildfire.Brigade.Fetch",
        BucketDuty.Deliver => "Wildfire.Brigade.Deliver",
        BucketDuty.ReturnWater => "Wildfire.Brigade.ReturnWater",
        BucketDuty.Return => "Wildfire.Brigade.Return",
        _ => null
    };
}
