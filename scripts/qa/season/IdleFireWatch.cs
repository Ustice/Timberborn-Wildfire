using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.Beavers;
using Timberborn.BehaviorSystem;
using Timberborn.Characters;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Follow the opening population through changes of activity. Sample the
// published field after each fire step, even across a long render frame.
public sealed class IdleFireWatch(EntityRegistry entities, FireSafetyField field, SpeedManager speed)
{
    internal bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "idle-fire"));
    private BehaviorManager[] residents;
    private readonly List<(uint Tick, int Index, string Site, string Behavior, string Action)> rows = new();
    private int steps;
    private float deadline;

    internal void Observe(Action<string> save, Action quit)
    {
        if (residents == null)
        {
            deadline = Time.realtimeSinceStartup + 300;
            save("opening");
            residents = entities.Entities.Where(e => e.GetComponent<Beaver>() && e.GetComponent<Character>().Alive)
                .OrderBy(e => e.EntityId).Select(e => e.GetComponent<BehaviorManager>()).ToArray();
            Sample(0);
            if (!rows.Any(r => r.Behavior == "WanderRootBehavior" &&
                r.Site is "Flames" or "Heat" or "Smoke" or "TaintedSmoke"))
                throw new InvalidDataException("No exposed wanderers on load");
            speed.ChangeSpeed(3);
        }
        if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Idle watch stalled");
        if (steps < 270) return;
        save("end");
        using (var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "residents.tsv")))
            foreach (var row in rows)
                file.WriteLine($"{row.Tick}\t{row.Index}\t{row.Site}\t{row.Behavior}\t{row.Action}");
        quit();
    }

    internal void OnFireStep(uint tick)
    {
        if (residents == null) return;
        Sample(tick);
        steps++;
    }

    private void Sample(uint tick)
    {
        var data = IncidentWatch.ReadField(field);
        var hazards = new WalkHazards(new FireGrid(data.Width, data.Height, data.Depth), data.Cells, data.TransportFields);
        for (int i = 0; i < residents.Length; i++)
        {
            var b = residents[i];
            if (!b || !b.GetComponent<Character>().Alive)
            {
                rows.Add((tick, i, "Gone", "-", "-"));
                continue;
            }
            string site = "Inside";
            if (!b.GetComponent<Enterer>().IsInside)
            {
                var p = b.Transform.position;
                var foot = new WalkPoint(p.x, p.z, p.y);
                site = hazards.Risk(foot) < 0 ? "OutsideGrid" : hazards.Inspect(foot)?.Hazard.ToString() ?? "Clear";
            }
            rows.Add((tick, i, site, b.RunningBehavior.Name ?? "-", b.RunningExecutor.Name ?? "-"));
        }
    }
}
