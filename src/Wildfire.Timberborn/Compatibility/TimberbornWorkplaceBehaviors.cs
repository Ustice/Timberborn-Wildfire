using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Compatibility;

// WorkerRootBehavior accepts the first non-releasing offer. Both ash jobs
// must yield priority while the workplace is lending a worker to the bell.
internal static class TimberbornWorkplaceBehaviors
{
    internal static void PrioritizeRoutine(Workplace workplace, WorkplaceBehavior owner, bool nativeFirst = false)
    {
        var current = workplace.WorkplaceBehaviors;
        int order = nativeFirst ? current.Count - 1 : 0;
        if (current.Count == 0 || ReferenceEquals(current[order], owner)) return;
        if (workplace.GetComponent<BorrowedDutyWorkplaceBehavior>()?.IsArmed == true) return;
        var list = TimberbornWorkplaceList.Mutable(workplace);
        int index = list.IndexOf(owner);
        if (index < 0) throw new InvalidOperationException("Ash behavior is absent from its workplace.");
        list.RemoveAt(index);
        list.Insert(order, owner);
    }
}
