using Timberborn.EntitySystem;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

// Count workplaces, not runners. A worker on shift can already be busy
// or carrying a bucket. Only normal dispatch can actually offer a trip.
internal readonly record struct BrigadeStaffing(int Participants, int Staffed)
{
    internal BellStandby? Shortage => Participants == 0 ? BellStandby.NoParticipation :
        Staffed == 0 ? BellStandby.NoCrew : null;
}

public sealed partial class FireBellMobilization
{
    internal BrigadeStaffing ReadStaffing(FireBellStation bell, HashSet<Guid>? ignitionSites = null)
    {
        int participants = 0, staffed = 0;
        foreach (var donor in Participants(bell))
        {
            participants++;
            if (ignitionSites?.Contains(donor.GetComponent<EntityComponent>().EntityId) == true) continue;
            if (HasCrew(donor.Workplace)) staffed++;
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
