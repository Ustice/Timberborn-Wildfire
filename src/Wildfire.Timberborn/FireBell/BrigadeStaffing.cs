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

    // The panel and call rotation need exact workplace counts.
    internal static BrigadeStaffing Count(FireBellStation bell) =>
        Survey(bell, null, stopAtFirstCrew: false);

    // A warning or burn confirmation needs one crew outside the proposed
    // fire. Recheck live consent and shifts even while the game is paused.
    internal static BellStandby? CoverageShortage(FireBellStation bell, HashSet<Guid>? ignitionSites) =>
        Survey(bell, ignitionSites, stopAtFirstCrew: true).Shortage;

    private static BrigadeStaffing Survey(FireBellStation bell, HashSet<Guid>? ignitionSites, bool stopAtFirstCrew)
    {
        var district = bell.GetComponent<DistrictBuilding>()?.District;
        if (district is null) return default;

        int participants = 0, staffed = 0;
        foreach (var donor in bell.Mobilization.Roster.Workplaces.Snapshot)
        {
            if (!donor || !donor.Volunteers ||
                !ReferenceEquals(donor.GetComponent<DistrictBuilding>()?.District, district)) continue;

            participants++;
            if (ignitionSites?.Contains(donor.GetComponent<EntityComponent>().EntityId) == true) continue;
            if (!HasCrew(donor.Workplace)) continue;
            staffed++;
            if (stopAtFirstCrew) break;
        }
        return new(participants, staffed);
    }

    private static bool HasCrew(Workplace workplace)
    {
        if (!ResponseWorkplace.Available(workplace)) return false;
        foreach (var worker in workplace.AssignedWorkers)
        {
            if (worker && worker.Employed && ReferenceEquals(worker.Workplace, workplace) &&
                worker.GetComponent<BorrowedDutyExecutor>() && worker.GetComponent<WorkerWorkingHours>().AreWorkingHours)
                return true;
        }
        return false;
    }
}
