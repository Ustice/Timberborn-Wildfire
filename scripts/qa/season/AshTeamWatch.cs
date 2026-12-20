using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.PrioritySystem;
using Timberborn.TemplateSystem;
using Timberborn.StatusSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Research;

// Both flags can see the same one-unit deposit. Let the normal job system choose workers.
internal sealed class AshTeamWatch
{
    private static readonly FieldInfo Cell = typeof(AshHarvestExecutor).GetField("_cell",
        BindingFlags.Instance | BindingFlags.NonPublic);
    private readonly Dictionary<Guid, AshHarvestPhase> phases = new();
    private readonly AshHarvestExecutor[] workers;
    private readonly bool resume;
    private readonly Dictionary<BlockObject, StatusToggle> warnings = new();
    private readonly Dictionary<BlockObject, bool> lastWarning = new();
    private bool started, settled, outbound, pending, returning;

    internal AshTeamWatch(EntityRegistry entities, BlockObject flag, GatherableSpec grade,
        AshHarvestExecutor[] workers, bool resume)
    {
        this.workers = workers;
        this.resume = resume;
        var neighbor = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Single(b => b && b.Positioned && !b.IsPreview && b.IsFinished &&
                b.GetComponent<TemplateSpec>().TemplateName == "GathererFlag.IronTeeth" &&
                b.Coordinates == new Vector3Int(61, 65, 16));
        var status = typeof(NothingToDoInRangeStatus).GetField("_nothingToDoInRangeStatus",
            BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (var b in new[] { flag, neighbor })
            warnings.Add(b, (StatusToggle)status.GetValue(b.GetComponent<NothingToDoInRangeStatus>()));
        if (resume) return;
        foreach (var workplace in new[] { flag, neighbor })
        {
            workplace.GetComponent<GatherablePrioritizer>().PrioritizeGatherable(grade);
            workplace.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        }
        neighbor.GetComponent<PausableBuilding>().Resume();
    }

    internal void Observe(Action<string> save, SpeedManager speed, Action quit, long revision)
    {
        if (!started) { started = true; speed.ChangeSpeed(1); }
        foreach (var pair in warnings)
        {
            bool idle = pair.Value.IsActive;
            if (lastWarning.TryGetValue(pair.Key, out bool wasIdle) && idle == wasIdle) continue;
            lastWarning[pair.Key] = idle;
            Debug.Log($"ASH_FLAG step={revision} x={pair.Key.Coordinates.x} warning={idle}");
        }
        int active = 0;
        bool ready = false, paid = false;
        foreach (var worker in workers)
        {
            if (!worker) continue;
            var id = worker.GetComponent<EntityComponent>().EntityId;
            var phase = worker.Phase;
            if (phase != AshHarvestPhase.Idle) active++;
            ready |= phase == AshHarvestPhase.ReadyToCollect;
            paid |= phase == AshHarvestPhase.Returning;
            phases.TryGetValue(id, out var last);
            if (last == phase) continue;
            phases[id] = phase;
            if (phase != AshHarvestPhase.Idle)
            {
                var job = worker.GetComponent<Worker>().Workplace.GetComponent<BlockObject>();
                Debug.Log($"ASH_ACTIVE step={revision} x={job.Coordinates.x} warning={warnings[job].IsActive} phase={phase}");
            }
            Debug.Log($"ASH_TEAM step={revision} worker={id} phase={phase} cell={Cell.GetValue(worker)}");
        }
        if (revision >= 96)
        {
            save("observed");
            Debug.Log("ASH_TEAM finished");
            quit();
            return;
        }
        if (!resume)
        {
            if (!settled && revision == 1) { settled = true; save("settled"); }
            if (!outbound && active > 0 && revision >= 3) { outbound = true; save("outbound"); }
            if (!pending && ready) { pending = true; save("pending"); }
            if (!returning && paid) { returning = true; save("carrying"); }
        }
        int desired = revision < 36 ? 1 : 3;
        if (speed.CurrentSpeed != desired) speed.ChangeSpeed(desired);
    }
}
