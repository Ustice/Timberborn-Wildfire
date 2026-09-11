using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.PrioritySystem;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Compatibility;

/// <summary>Player preferences only; no employment, body state, stock or fuel is duplicated.</summary>
internal sealed record TimberbornRebuildWorkplaceSettings(int Workers, string WorkerType,
    Priority Priority, bool Volunteers, bool Paused)
{
    internal static TimberbornRebuildWorkplaceSettings Capture(BlockObject source)
    {
        var workplace = source.GetComponent<Workplace>();
        var workerType = source.GetComponent<WorkplaceWorkerType>();
        var priority = source.GetComponent<WorkplacePriority>();
        var brigade = source.GetComponent<FireBrigadeWorkplace>();
        var pause = source.GetComponent<PausableBuilding>();
        if (workplace is null || workerType is null || priority is null || brigade is null || pause is null)
            throw new NotSupportedException("Native reconstruction requires complete workplace preferences.");
        return new(workplace.DesiredWorkers, workerType.WorkerType, priority.Priority, brigade.Volunteers, pause.Paused);
    }

    internal void ApplyTo(BlockObject target)
    {
        var workplace = target.GetComponent<Workplace>();
        if (Workers < 1 || Workers > workplace.MaxWorkers)
            throw new InvalidOperationException("Replacement workplace cannot retain the requested staffing count.");
        while (workplace.DesiredWorkers < Workers) workplace.IncreaseDesiredWorkers();
        while (workplace.DesiredWorkers > Workers) workplace.DecreaseDesiredWorkers();
        target.GetComponent<WorkplaceWorkerType>().SetWorkerType(WorkerType);
        target.GetComponent<WorkplacePriority>().SetPriority(Priority);
        target.GetComponent<FireBrigadeWorkplace>().SetVolunteers(Volunteers);
        var pause = target.GetComponent<PausableBuilding>();
        if (Paused) pause.Pause(); else pause.Resume();
        if (Capture(target) != this)
            throw new InvalidOperationException("Replacement workplace rejected a retained player preference.");
    }
}
