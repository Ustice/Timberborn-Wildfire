using Timberborn.Common;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.FireResponse;

// Timberborn tries jobs in order until one accepts. Apply the player's
// routine priority underneath any temporary Fire Bell offer.
internal static class WorkplaceJobOrder
{
    private enum RoutinePosition { First, BeforeIdle }

    internal static void PlaceFertilizer(Workplace workplace, WorkplaceBehavior job) =>
        PlaceRoutine(workplace, job, RoutinePosition.First);

    internal static void PlaceAsh(Workplace workplace, WorkplaceBehavior job, GatheringPriority priority) =>
        PlaceRoutine(workplace, job,
            priority == GatheringPriority.PlantsFirst ? RoutinePosition.BeforeIdle : RoutinePosition.First);

    private static void PlaceRoutine(Workplace workplace, WorkplaceBehavior job, RoutinePosition position)
    {
        var jobs = workplace.WorkplaceBehaviors;
        if (jobs.Count == 0) return;
        int index = RoutineIndex(jobs, job, position);
        if (index < jobs.Count && ReferenceEquals(jobs[index], job)) return;

        var offer = workplace.GetComponent<BorrowedDutyWorkplaceBehavior>();
        var armed = offer?.IsArmed == true ? offer : null;
        if (position == RoutinePosition.First && armed is not null && jobs.Count > 1 &&
            ReferenceEquals(jobs[0], armed) && ReferenceEquals(jobs[1], job)) return;

        // A priority change can move either neighbor of the bell. Restore
        // it first so the next promotion remembers the revised order.
        offer?.RestoreOrder();
        var mutable = TimberbornWorkplaceList.Mutable(workplace);
        if (!mutable.Remove(job)) throw new InvalidOperationException("Ash behavior is absent from its workplace.");
        mutable.Insert(RoutineIndex(workplace.WorkplaceBehaviors, job, position), job);
        armed?.Promote();
    }

    private static int RoutineIndex(ReadOnlyList<WorkplaceBehavior> jobs, WorkplaceBehavior job, RoutinePosition position)
    {
        if (position == RoutinePosition.First) return 0;

        // The idle walk always accepts. Count only the jobs that will
        // precede ours once it leaves its current position.
        int index = 0;
        foreach (var other in jobs)
        {
            if (other is WaitInsideIdlyWorkplaceBehavior) break;
            if (!ReferenceEquals(other, job)) index++;
        }
        return index;
    }
}
