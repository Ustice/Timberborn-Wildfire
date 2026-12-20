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

// Sample the previous field near outdoor residents. The live observation
// buffers can change in place. Never infer a pre-existing fire from a later
// reading, or ask the pathfinder for routes while observing native traffic.
internal sealed class TrafficWatch(EntityRegistry entities, FireSafetyField field, TrafficBypass bypass)
{
    private BehaviorManager[] residents;
    private Dictionary<Vector3Int, string> previous = new(), current = new();
    private readonly List<string> rows = new();

    public void Observe(uint tick)
    {
        residents ??= entities.Entities.Where(e => e.GetComponent<Beaver>() && e.GetComponent<Character>().Alive)
            .OrderBy(e => e.EntityId).Select(e => e.GetComponent<BehaviorManager>()).ToArray();
        var data = IncidentWatch.ReadField(field);
        var risks = new WalkHazards(new FireGrid(data.Width, data.Height, data.Depth), data.Cells, data.TransportFields);
        current.Clear();
        for (int i = 0; i < residents.Length; i++)
        {
            var b = residents[i];
            if (!b || !b.GetComponent<Character>().Alive || b.GetComponent<Enterer>().IsInside)
            {
                rows.Add($"{tick}\t{i}\t-\tAbsent\t-\t-\t-\t-");
                continue;
            }
            var tile = Vector3Int.FloorToInt(b.Transform.position);
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            {
                var p = tile + new Vector3Int(x, 0, z);
                if (!current.ContainsKey(p)) current.Add(p, Site(p));
            }
            var walker = b.GetComponent<Walker>();
            string end = "-";
            if (!walker.Stopped() && walker.PathCorners.Count > 0)
            {
                bypass?.Observe(tick, i, walker, risks);
                end = Site(Vector3Int.FloorToInt(walker.PathCorners[walker.PathCorners.Count - 1].Position));
            }
            previous.TryGetValue(tile, out var prior);
            rows.Add($"{tick}\t{i}\t{tile.x},{tile.z},{tile.y}\t{current[tile]}\t{prior ?? "-"}\t{end}\t{b.RunningBehavior.Name ?? "-"}\t{b.RunningExecutor.Name ?? "-"}");
        }
        (previous, current) = (current, previous);

        string Site(Vector3Int p)
        {
            var foot = new WalkPoint(p.x, p.z, p.y);
            return risks.Risk(foot) < 0 ? "Outside" : risks.Inspect(foot)?.Hazard.ToString() ?? "Clear";
        }
    }

    public void Finish()
    {
        File.WriteAllLines(Path.Combine(GroveDrill.Directory, "traffic.tsv"), rows);
        bypass?.Finish();
    }
}
