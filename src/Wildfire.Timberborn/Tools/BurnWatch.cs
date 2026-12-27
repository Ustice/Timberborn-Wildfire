using Timberborn.Localization;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tools;

internal static class BurnWatch
{
    internal static List<string> Describe(PlannedBurn plan, ILoc loc, WorkingHoursManager hours, IDayNightCycle clock)
    {
        var lines = new List<string> { loc.T("Wildfire.Burn.Sites", plan.Sites.Length, plan.OutsideResponseRange) };
        if (plan.SitesWithoutDistrict > 0)
            lines.Add(loc.T("Wildfire.Burn.Disconnected", plan.SitesWithoutDistrict));
        if (plan.InRangeWithoutStaff > 0)
            lines.Add(loc.T("Wildfire.Burn.Unstaffed", plan.InRangeWithoutStaff));
        if (plan.SitesOffDuty > 0)
            lines.Add(loc.T("Wildfire.Burn.OffDuty", plan.SitesOffDuty));
        if (plan.SitesAwaitingKeeper > 0)
            lines.Add(loc.T("Wildfire.Burn.AwaitingKeeper", plan.SitesAwaitingKeeper));
        if (plan.SitesWithoutBrigade > 0)
            lines.Add(loc.T("Wildfire.Burn.NoBrigade", plan.SitesWithoutBrigade));
        if (plan.SitesWithoutBrigadeStaff > 0)
            lines.Add(loc.T("Wildfire.Burn.NoCrew", plan.SitesWithoutBrigadeStaff));
        if (plan.SitesWithDistantCrew > 0)
            lines.Add(loc.T("Wildfire.Burn.DistantCrew", plan.SitesWithDistantCrew, FireBellStation.ResponseRange));
        if (plan.SitesWithoutBucketStorage > 0)
            lines.Add(loc.T("Wildfire.Burn.NoBucketStorage", plan.SitesWithoutBucketStorage));
        if (plan.SitesWithoutNearbyPickup > 0)
            lines.Add(loc.T("Wildfire.Burn.NoPickup", plan.SitesWithoutNearbyPickup));
        if (plan.SitesWithWardenAway > 0)
            lines.Add(loc.T("Wildfire.Burn.WardenAway", plan.SitesWithWardenAway, plan.Sites.Length));
        if (plan.SitesWithoutWardenWater > 0)
            lines.Add(loc.T("Wildfire.Burn.NoWater", plan.SitesWithoutWardenWater));
        if (hours.AreWorkingHours && EndingSoon(plan, hours.WorkedPartOfDay, hours.EndHours - clock.HoursPassedToday))
            lines.Add(loc.T("Wildfire.Burn.ShiftEnding"));
        return lines;
    }

    // Both response posts employ beavers. A staffed post waiting on water
    // or volunteers can still miss a call before the workday ends.
    internal static bool EndingSoon(PlannedBurn plan, float workedPartOfDay, float hoursLeft) =>
        workedPartOfDay is > 0 and < 1 && hoursLeft is > 0 and <= 1 &&
        plan.Sites.Length > plan.OutsideResponseRange + plan.SitesWithoutDistrict +
            plan.InRangeWithoutStaff + plan.SitesOffDuty + plan.SitesAwaitingKeeper;
}
