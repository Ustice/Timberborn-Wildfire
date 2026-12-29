using Timberborn.Localization;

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

    internal static string Describe(BrigadeReport report, ILoc loc)
    {
        var activity = report.Crew;
        var key = activity.Message(report.Standby, report.Pending, report.Burning);
        return key switch
        {
            "Wildfire.FireBell.Crew" or "Wildfire.FireBell.CrewWithWater" => DescribeCrew(activity, loc),
            "Wildfire.FireBell.OutOfRange" => loc.T(key, FireBellStation.ResponseRange),
            "Wildfire.FireBell.AllReturning" => loc.T(key, activity.Returning),
            "Wildfire.FireBell.AllReturningWithWater" when activity.WithWater == activity.Returning =>
                loc.T("Wildfire.FireBell.AllCarrying", activity.Returning),
            "Wildfire.FireBell.AllReturningWithWater" => loc.T(key, activity.Returning, activity.WithWater),
            _ => loc.T(key)
        };
    }

    // Format only occupied phases. A detour is still a delivery, and
    // unused water belongs to the runners on their way back.
    private static string DescribeCrew(BrigadeActivity crew, ILoc loc)
    {
        string line = string.Empty;
        void Add(string text) => line = line.Length == 0 ? text : loc.T("Wildfire.FireBell.Crew", line, text);

        if (crew.FromTanks > 0)
            Add(loc.T("Wildfire.FireBell.CrewFetchingTank", crew.FromTanks));
        if (crew.Fetching > crew.FromTanks)
            Add(loc.T(crew.FromTanks == 0 ? "Wildfire.FireBell.CrewFetching" : "Wildfire.FireBell.CrewFetchingShore",
                crew.Fetching - crew.FromTanks));
        if (crew.Delivering > 0)
            Add(crew.Detouring > 0
                ? loc.T("Wildfire.FireBell.CrewDetour", crew.Delivering, crew.Detouring)
                : loc.T("Wildfire.FireBell.CrewDelivering", crew.Delivering));
        if (crew.Returning > 0)
            Add(crew.WithWater switch
            {
                0 => loc.T("Wildfire.FireBell.CrewReturning", crew.Returning),
                var n when n == crew.Returning => loc.T("Wildfire.FireBell.CrewCarrying", n),
                _ => loc.T("Wildfire.FireBell.CrewWithWater", crew.Returning, crew.WithWater)
            });
        return line;
    }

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

    internal static string? Message(this BucketDuty duty, bool fromTank = false) => duty switch
    {
        BucketDuty.Holding => "Wildfire.Brigade.Holding",
        BucketDuty.Fetch when fromTank => "Wildfire.Brigade.FetchTank",
        BucketDuty.Fetch => "Wildfire.Brigade.Fetch",
        BucketDuty.Deliver => "Wildfire.Brigade.Deliver",
        BucketDuty.ReturnWater => "Wildfire.Brigade.ReturnWater",
        BucketDuty.Return => "Wildfire.Brigade.Return",
        _ => null
    };
}
