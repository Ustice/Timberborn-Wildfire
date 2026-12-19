using System;
using System.IO;
using System.Linq;
using Timberborn.Beavers;
using Timberborn.BehaviorSystem;
using Timberborn.EntitySystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Observe only. Follow the same residents even if they change activities.
public sealed class IdleFireWatch(EntityRegistry entities, FireSafetyField field, SpeedManager speed)
{
    internal bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "idle-fire"));
    private BehaviorManager[] residents;
    private long previous = -1;
    private float deadline;
    internal void Observe(Action<string> save, Action quit)
    {
        if (residents == null)
        {
            deadline = Time.realtimeSinceStartup + 240;
            save("opening");
            residents = entities.Entities.Where(e => e.GetComponent<Beaver>())
                .Select(e => e.GetComponent<BehaviorManager>())
                .Where(b => b.RunningBehavior.Name == "WanderRootBehavior" && !field.SafePosition(b.Transform.position))
                .OrderBy(b => b.Transform.position.x).ToArray();
            if (residents.Length == 0) throw new InvalidDataException("No exposed wanderers on load");
            speed.ChangeSpeed(3);
        }
        if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Idle watch stalled");
        if (previous == field.Revision) return;
        previous = field.Revision;
        for (var i = 0; i < residents.Length; i++)
        {
            var b = residents[i];
            var p = b.Transform.position;
            Debug.Log($"IDLE_FIRE age={previous} n={i} safe={field.SafePosition(p)} pos={p.ToString("F2")} behavior={b.RunningBehavior.Name} action={b.RunningExecutor.Name}");
        }
        if (previous < 80) return;
        save("end");
        quit();
    }
}
