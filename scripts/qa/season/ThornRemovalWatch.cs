using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.BuilderPrioritySystem;
using Timberborn.Demolishing;
using Timberborn.EntitySystem;
using Timberborn.MapIndexSystem;
using Timberborn.PrioritySystem;
using Timberborn.ReservableSystem;
using Timberborn.SoilBarrierSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;

namespace Wildfire.Research;

// Isolate the native effects of losing an obstacle while a builder owns the job.
// No ignition or edits to the fire field. A third obstacle stays in place.
public sealed class ThornRemovalWatch(EntityRegistry entities, EntityService service, SpeedManager speed,
    PlayerClock clock, SoilBarrierMap barriers, MapIndexService indices)
{
    private static readonly string Marker = Path.Combine(GroveDrill.Directory, "thorns");
    public bool Active { get; } = File.Exists(Marker);

    private enum Phase { Approaching, Working, Released }
    private Phase phase;
    private int previous = -1;
    private float deadline;
    private Demolishable target;
    private Demolisher[] crew;
    private int removedAt;
    private bool interrupted;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        int step = clock.CompletedSteps;
        if (previous < 0) Start();
        if (Time.realtimeSinceStartup > deadline || step > 150) throw new TimeoutException("Thorn removal stalled");
        if (previous == step) return;
        previous = step;
        if (step < 3) return; // Let the native soil map commit its queued changes.

        if (phase == Phase.Released)
        {
            if (step < removedAt + 15) return;
            RequireBarrier(62, false);
            RequireBarrier(65, false);
            RequireBarrier(71, true);
            if (!interrupted) throw new InvalidDataException("Reserved work did not report interruption");
            checkpoint("cleared");
            Debug.Log("THORNS cleared");
            quit();
            return;
        }

        if (phase == Phase.Approaching && !target.IsMarked) Mark();
        var worker = Worker();
        if (!worker) return;
        bool working = target.DemolishingProgress > 0;
        if (phase == Phase.Working && !working) return;
        if (phase == Phase.Approaching && working) throw new InvalidDataException("Missed the outbound trip");
        Remove(worker, step, checkpoint);
    }

    private void Remove(Demolisher worker, int step, Action<string> checkpoint)
    {
        bool working = phase == Phase.Working;
        RequireBarrier(working ? 65 : 62, true);
        if (working)
        {
            checkpoint("working");
            if (Worker() != worker) throw new InvalidDataException("Worker changed during save");
            worker.GetComponent<DemolishExecutor>().WorkFinished += OnFinished;
        }
        if (!target.GetComponent<BlockObject>().CanDelete()) throw new InvalidDataException("Blocked native removal");
        Debug.Log($"THORNS remove={phase} worker={worker.GetComponent<EntityComponent>().EntityId} step={step}");
        service.Delete(target);
        if (Worker()) throw new InvalidDataException("Stale demolition reservation");
        if (working)
        {
            phase = Phase.Released;
            removedAt = step;
            speed.ChangeSpeed(3);
        }
        else
        {
            phase = Phase.Working;
            target = Find(65);
            Mark();
        }
    }

    private void Start()
    {
        deadline = Time.realtimeSinceStartup + 180;
        crew = entities.Entities.Select(e => e.GetComponent<Demolisher>()).Where(worker => worker).ToArray();
        bool resume = File.ReadAllText(Marker) == "resume";
        phase = resume ? Phase.Working : Phase.Approaching;
        target = Find(resume ? 65 : 62);
        if (resume && (!target.IsMarked || target.DemolishingProgress <= 0 || Worker() == null))
            throw new InvalidDataException("Lost the reserved demolition across reload");
        speed.ChangeSpeed(3);
    }

    private void OnFinished(object sender, WorkFinishedEventArgs result)
    {
        ((DemolishExecutor)sender).WorkFinished -= OnFinished;
        interrupted = !result.WasCompleted;
    }

    private static Vector3Int Plot(int x) => new(x, 68, 5);

    private void RequireBarrier(int x, bool expected)
    {
        int index = indices.CoordinatesToIndex3D(Plot(x));
        if (barriers.FullMoistureBarriers[index] != expected || barriers.ContaminationBarriers[index] != expected)
            throw new InvalidDataException($"Unexpected soil barriers at {Plot(x)}");
    }

    private Demolishable Find(int x) => entities.Entities
        .Single(e => e.GetComponent<Demolishable>() && e.GetComponent<BlockObject>().Coordinates == Plot(x) &&
            e.GetComponent<TemplateSpec>().TemplateName == "Thorns").GetComponent<Demolishable>();

    private Demolisher Worker() => crew.SingleOrDefault(w => w && w.HasReservedDemolishable &&
        ReferenceEquals(w.Demolishable, target));

    private void Mark()
    {
        target.GetComponent<BuilderPrioritizable>().SetPriority(Priority.VeryHigh);
        target.Mark();
    }
}
