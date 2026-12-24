using Timberborn.Common;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.FireResponse;

// Timberborn tries jobs in order until one accepts. A temporary Fire Bell
// offer gets first refusal over either routine position.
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
        int slot = position == RoutinePosition.First ? 0 : IdleIndex(jobs) - 1;
        if (slot >= 0 && ReferenceEquals(jobs[slot], job)) return;

        // Read the offer once before mutating the list. A job immediately
        // behind a ringing bell is already first among routine jobs.
        var bell = workplace.GetComponent<BorrowedDutyWorkplaceBehavior>();
        var activeOffer = bell?.IsArmed == true ? bell : null;
        if (activeOffer is not null && position == RoutinePosition.First && jobs.Count > 1 &&
            ReferenceEquals(jobs[0], activeOffer) && ReferenceEquals(jobs[1], job)) return;

        // Move the job in the ordinary list so promotion remembers its new neighbors.
        bell?.RestoreOrder();
        Move(workplace, job, position);
        activeOffer?.Promote();
    }

    private static void Move(Workplace workplace, WorkplaceBehavior job, RoutinePosition position)
    {
        var jobs = TimberbornWorkplaceList.Mutable(workplace);
        if (!jobs.RemoveInstance(job)) throw new InvalidOperationException("Routine job is absent from its workplace.");
        jobs.Insert(position == RoutinePosition.First ? 0 : IdleIndex(workplace.WorkplaceBehaviors), job);
    }

    // The first idle walk always accepts. Without one, ash is the last fallback.
    private static int IdleIndex(ReadOnlyList<WorkplaceBehavior> jobs)
    {
        for (int i = 0; i < jobs.Count; i++)
            if (jobs[i] is WaitInsideIdlyWorkplaceBehavior) return i;
        return jobs.Count;
    }
}
