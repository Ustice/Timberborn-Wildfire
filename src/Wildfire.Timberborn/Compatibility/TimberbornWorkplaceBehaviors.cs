using Timberborn.Common;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Compatibility;

internal enum RoutinePosition { First, BeforeIdle }

// WorkerRootBehavior accepts the first non-releasing offer. Both ash jobs
// must yield priority while the workplace is lending a worker to the bell.
internal static class TimberbornWorkplaceBehaviors
{
    internal static void PlaceRoutine(Workplace workplace, WorkplaceBehavior owner, RoutinePosition position)
    {
        var current = workplace.WorkplaceBehaviors;
        int order = position == RoutinePosition.BeforeIdle ? BeforeIdle(current, owner) : 0;
        if (current.Count == 0 || (order < current.Count && ReferenceEquals(current[order], owner))) return;
        if (workplace.GetComponent<BorrowedDutyWorkplaceBehavior>()?.IsArmed == true) return;
        var list = TimberbornWorkplaceList.Mutable(workplace);
        int index = list.IndexOf(owner);
        if (index < 0) throw new InvalidOperationException("Ash behavior is absent from its workplace.");
        list.RemoveAt(index);
        list.Insert(order, owner);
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
