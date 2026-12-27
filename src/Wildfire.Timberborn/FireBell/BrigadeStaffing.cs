using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

// Count workplaces, not runners. A worker on shift can already be busy
// or carrying a bucket. Only normal dispatch can actually offer a trip.
internal readonly record struct BrigadeStaffing(int Participants, int Staffed)
{
    internal BellStandby? Shortage => Participants == 0 ? BellStandby.NoParticipation :
        Staffed == 0 ? BellStandby.NoCrew : null;

    internal static BrigadeStaffing Count(FireBellStation bell)
    {
        int participants = 0, staffed = 0;
        foreach (var donor in Participating(bell))
        {
            participants++;
            if (CrewShortage(donor.Workplace, null) is null) staffed++;
        }
        return new(participants, staffed);
    }

    // Alerts describe staffing. Before a burn, also check whether any volunteer
    // starts within call range, excluding workplaces the player intends to light.
    internal static BellStandby? CoverageShortage(FireBellStation bell, HashSet<Guid>? ignitionSites)
    {
        var shortage = BellStandby.NoParticipation;
        foreach (var donor in Participating(bell))
        {
            if (shortage == BellStandby.NoParticipation) shortage = BellStandby.NoCrew;
            if (ignitionSites?.Contains(donor.GetComponent<EntityComponent>().EntityId) == true) continue;
            var issue = CrewShortage(donor.Workplace, ignitionSites is null ? null : bell);
            if (issue is null) return null;
            if (issue == BellStandby.OutOfRange) shortage = BellStandby.OutOfRange;
        }
        return shortage;
    }

    private static IEnumerable<FireBrigadeWorkplace> Participating(FireBellStation bell)
    {
        var district = bell.GetComponent<DistrictBuilding>()?.District;
        if (district is null) yield break;
        foreach (var donor in bell.Mobilization.Roster.Workplaces.Snapshot)
            if (donor && donor.Volunteers &&
                ReferenceEquals(donor.GetComponent<DistrictBuilding>()?.District, district))
                yield return donor;
    }

    private static BellStandby? CrewShortage(Workplace workplace, FireBellStation? checkRange)
    {
        if (!ResponseWorkplace.Available(workplace)) return BellStandby.NoCrew;
        var shortage = BellStandby.NoCrew;
        foreach (var worker in workplace.AssignedWorkers)
        {
            if (!worker) continue;
            var actor = worker.GetComponent<BorrowedDutyExecutor>();
            if (!actor || !ResponseWorkplace.OnShiftAt(worker, workplace)) continue;
            if (checkRange is null || checkRange.Covers(actor.ResponseOrigin)) return null;
            shortage = BellStandby.OutOfRange;
        }
        return shortage;
    }
}
