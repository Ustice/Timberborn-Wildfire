using System.Runtime.CompilerServices;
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
        int assigned = OccupancyComponents<Workplace>(blockObject).Sum(static w => w.NumberOfAssignedWorkers);
        int inside = OccupancyComponents<Enterable>(blockObject).Sum(static e => e.NumberOfEnterersInside);
        int interrupted = 0;
        foreach (var workplace in OccupancyComponents<Workplace>(blockObject))
        {
            int count = workplace.NumberOfAssignedWorkers;
            if (count > 0) workplace.UnassignAllWorkers();
            interrupted = checked(interrupted + count);
        }
        return new(assigned, inside, interrupted);
    }

    private static T[] OccupancyComponents<T>(BlockObject blockObject) where T : BaseComponent =>
        blockObject.GetComponentsAllocating<T>()
            .Concat(blockObject.Transform.GetComponentsInChildren<T>(includeInactive: true))
            .GroupBy(static component => RuntimeHelpers.GetHashCode(component))
            .Select(static group => group.First())
            .ToArray();

    internal static bool HasInterruptibleUse(BlockObject blockObject)
    {
        return OccupancyComponents<Workplace>(blockObject).Length > 0 ||
            OccupancyComponents<Enterable>(blockObject).Length > 0 ||
            OccupancyComponents<Accessible>(blockObject).Any(static accessible => accessible.Accesses.Count > 0);
    }
}
