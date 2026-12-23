using Timberborn.Common;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Compatibility;

internal enum RoutinePosition { First, BeforeIdle }

// WorkerRootBehavior tries jobs in order. The bell gets first refusal,
// then the worker follows the current gathering or planting priority.
internal static class TimberbornWorkplaceBehaviors
{
    internal static void PlaceRoutine(Workplace workplace, WorkplaceBehavior owner, RoutinePosition position)
    {
        int RoutineIndex() => position == RoutinePosition.First ? 0 : BeforeIdle(workplace.WorkplaceBehaviors, owner);

        var current = workplace.WorkplaceBehaviors;
        if (current.Count == 0) return;
        int order = RoutineIndex();
        if (order < current.Count && ReferenceEquals(current[order], owner)) return;

        var bell = workplace.GetComponent<BorrowedDutyWorkplaceBehavior>();
        var armed = bell?.IsArmed == true ? bell : null;
        if (armed is not null && position == RoutinePosition.First && current.Count > 1 &&
            ReferenceEquals(current[0], armed) && ReferenceEquals(current[1], owner)) return;

        // Change the ordinary order first. Either neighbor of the promoted
        // offer can move, so take a fresh snapshot when promoting it again.
        bell?.RestoreOrder();
        var list = TimberbornWorkplaceList.Mutable(workplace);
        int index = list.IndexOf(owner);
        if (index < 0) throw new InvalidOperationException("Ash behavior is absent from its workplace.");
        list.RemoveAt(index);
        list.Insert(RoutineIndex(), owner);
        armed?.Promote();
    }

    // The native idle walk always claims the turn. Count only the jobs
    // that will precede this one after removing it from its old position.
    private static int BeforeIdle(ReadOnlyList<WorkplaceBehavior> behaviors, WorkplaceBehavior owner)
    {
        int index = 0;
        foreach (var behavior in behaviors)
        {
            if (behavior is WaitInsideIdlyWorkplaceBehavior) break;
            if (!ReferenceEquals(behavior, owner)) index++;
        }
        return index;
    }
}
