using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.Beavers;
using Timberborn.BehaviorSystem;
using Timberborn.Characters;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.WalkingSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Retain just the previous published field. The coordinator publishes
// independent planes, so even a fast walker changing levels can be checked
// at the new tile without copying the grid or predicting the next step.
internal sealed class TrafficWatch(EntityRegistry entities, FireSafetyField field, TrafficBypass bypass)
{
    private BehaviorManager[] residents;
    private WalkHazards? previous;
    private readonly List<string> rows = new();

    public int IndexOf(BehaviorManager resident) => System.Array.IndexOf(residents, resident);

    public void Observe(uint tick)
    {
        residents ??= entities.Entities.Where(e => e.GetComponent<Beaver>() && e.GetComponent<Character>().Alive)
            .OrderBy(e => e.EntityId).Select(e => e.GetComponent<BehaviorManager>()).ToArray();
        var data = IncidentWatch.ReadField(field);
        var risks = new WalkHazards(new FireGrid(data.Width, data.Height, data.Depth), data.Cells, data.TransportFields);
        for (int i = 0; i < residents.Length; i++)
        {
            var b = residents[i];
            if (!b || !b.GetComponent<Character>().Alive || b.GetComponent<Enterer>().IsInside)
            {
                rows.Add($"{tick}\t{i}\t-\tAbsent\t-\t-\t-\t-");
                continue;
            }
            var tile = Vector3Int.FloorToInt(b.Transform.position);
            var walker = b.GetComponent<Walker>();
            string end = "-";
            if (!walker.Stopped() && walker.PathCorners.Count > 0)
            {
                bypass?.Observe(tick, i, walker, risks);
                end = Site(risks, Vector3Int.FloorToInt(walker.PathCorners[walker.PathCorners.Count - 1].Position));
            }
            var prior = previous is { } last ? Site(last, tile) : "-";
            rows.Add($"{tick}\t{i}\t{tile.x},{tile.z},{tile.y}\t{Site(risks, tile)}\t{prior}\t{end}\t{b.RunningBehavior.Name ?? "-"}\t{b.RunningExecutor.Name ?? "-"}");
        }
        previous = risks;
    }

    private static string Site(WalkHazards risks, Vector3Int p)
    {
        var foot = new WalkPoint(p.x, p.z, p.y);
        return risks.Risk(foot) < 0 ? "Outside" : risks.Inspect(foot)?.Hazard.ToString() ?? "Clear";
    }

    public void Finish()
    {
        previous = null;
        File.WriteAllLines(Path.Combine(GroveDrill.Directory, "traffic.tsv"), rows);
        bypass?.Finish();
    }
}
