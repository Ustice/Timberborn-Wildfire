using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EnterableSystem;
using Timberborn.Navigation;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.Consequences;

internal readonly record struct StructureOccupancy(int AssignedWorkerCount, int EnterersInsideCount, int Interrupted)
{
    internal int CandidateCount => AssignedWorkerCount + EnterersInsideCount;

    internal static StructureOccupancy Interrupt(BlockObject blockObject)
    {
        var workplaces = StructureComponents.Find<Workplace>(blockObject);
        int assigned = workplaces.Sum(static w => w.NumberOfAssignedWorkers);
        int inside = StructureComponents.Find<Enterable>(blockObject).Sum(static e => e.NumberOfEnterersInside);
        int interrupted = 0;
        foreach (var workplace in workplaces)
        {
            int count = workplace.NumberOfAssignedWorkers;
            if (count > 0) workplace.UnassignAllWorkers();
            interrupted = checked(interrupted + count);
        }
        return new(assigned, inside, interrupted);
    }

    internal static bool HasInterruptibleUse(BlockObject blockObject)
    {
        return StructureComponents.Find<Workplace>(blockObject).Length > 0 ||
            StructureComponents.Find<Enterable>(blockObject).Length > 0 ||
            StructureComponents.Find<Accessible>(blockObject).Any(static accessible => accessible.Accesses.Count > 0);
    }
}

// Native components can also appear under the Unity transform. Take one
// snapshot before any evacuation or recovery callbacks can modify the block.
internal static class StructureComponents
{
    internal static T[] Find<T>(BlockObject blockObject) where T : BaseComponent =>
        blockObject.GetComponentsAllocating<T>()
            .Concat(blockObject.Transform.GetComponentsInChildren<T>(includeInactive: true))
            .Distinct(NativeReference<T>.Instance)
            .ToArray();
}
