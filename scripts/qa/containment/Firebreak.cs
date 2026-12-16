using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Private Lakes saves. Replay the same pine with both observed clocks and
// winds. The three extra branches change only the two saplings' slots.
internal static class Firebreak
{
    internal static void Compare(string folder, ComputeShader shader, TextWriter output)
    {
        string FileAt(string name) => Path.Combine(folder, name);
        var stand = NativeBench.ReadField(FileAt("stand"));
        var gap = NativeBench.ReadField(FileAt("gap"));
        if (stand.Tick != 123 || gap.Tick != 117 || stand.Grid != new FireGrid(256, 256, 33) ||
            stand.Grid != gap.Grid || stand.Seed != gap.Seed || stand.Parameters != gap.Parameters)
            throw new InvalidDataException("Expected the paired Lakes openings.");
        int root = stand.Grid.ToIndex(98, 138, 3);
        var starts = new Dictionary<string, FireSimSnapshot>
        {
            ["stand"] = stand, ["gap"] = gap,
            ["clearX"] = Clear(stand, gap, root + 1),
            ["clearY"] = Clear(stand, gap, root + stand.Grid.Width),
            ["clearBoth"] = Clear(stand, gap, root + 1, root + stand.Grid.Width)
        };
        var links = starts.ToDictionary(pair => pair.Key, pair => Preview(pair.Value, root));
        if (links["stand"] != 100 || links["gap"] != 0 || links["clearBoth"] != 0)
            throw new InvalidDataException("Unexpected contact around the selected pine.");
        var rolls = new[] { stand.Seed }.Concat(File.ReadLines(FileAt("firebreak-seeds")).Select(uint.Parse)).ToArray();
        if (rolls.Distinct().Count() != rolls.Length) throw new InvalidDataException("Repeated seed.");

        output.WriteLine("seed,field,weather,tick,firstSpread,peak,lastFlame,flameSteps,remaining,spent,reached,columns,lostColumns,linked");
        foreach (string weather in new[] { "stand", "gap" })
        {
            var wind = NativeBench.ReadWind(FileAt(weather + ".wind"));
            uint tick = starts[weather].Tick;
            foreach (uint seed in rolls)
            foreach (var pair in starts)
            {
                var source = pair.Value with { Seed = seed, Tick = tick };
                string result = Replay(source, shader, wind, root);
                output.WriteLine($"{seed},{pair.Key},{weather},{tick},{result},{links[pair.Key]}");
                output.Flush();
            }
        }
    }

    private static int Preview(FireSimSnapshot source, int root)
    {
        uint target = source.TargetIds[root];
        if (target == 0 || source.PendingChanges.Length != 0 || source.Cells.Any(cell => (cell & 0xe0f0) != 0))
            throw new InvalidDataException("Expected a cold field with no pending changes.");
        var indices = Enumerable.Range(0, source.Grid.CellCount).Where(i => source.TargetIds[i] == target).ToArray();
        var tree = new IgnitionFootprint(Guid.Empty, 3, indices);
        var preview = new BurnPreviewTracer().Trace(source.Grid, source.Cells, new[] { tree });
        var review = PlannedBurn.Inspect(source.Grid, source.Cells, default, new[] { tree });
        if (indices.Length != 3 || preview.Sites.Single().Cell != root || preview.ConnectedTiles != review.ConnectedTiles)
            throw new InvalidDataException("Pine preview disagrees with the review.");
        return preview.ConnectedTiles;
    }

    // Copy the actual vacant cells into an independent snapshot. A material
    // identity cannot remain known once its last occupied slot is gone.
    private static FireSimSnapshot Clear(FireSimSnapshot stand, FireSimSnapshot gap, params int[] bases)
    {
        var source = FireSimSnapshotValidation.ValidateAndClone(stand);
        var retired = new HashSet<FireSimMaterialIdentity>();
        foreach (int start in bases)
        for (int floor = 0; floor < 3; floor++)
        {
            int i = start + floor * source.Grid.Width * source.Grid.Height;
            if (PackedCell.Fuel(stand.Cells[i]) != 8 || stand.TargetIds[i] != stand.TargetIds[start] ||
                gap.Cells[i] != 0 || gap.TargetIds[i] != 0 || gap.SlotIds[i] != 0)
                throw new InvalidDataException("Missing sapling or occupied gap.");
            retired.Add(new FireSimMaterialIdentity(source.TargetIds[i], source.SlotIds[i]));
            source.Cells[i] = gap.Cells[i];
            source.CompanionFields[i] = gap.CompanionFields[i];
            source.TargetIds[i] = gap.TargetIds[i];
            source.SlotIds[i] = gap.SlotIds[i];
            source.TransportFields[i] = gap.TransportFields[i];
        }
        var authority = source.MaterialAuthority;
        var known = authority.KnownSlots.Where(slot => !retired.Contains(slot)).ToArray();
        if (known.Length + bases.Length * 3 != authority.KnownSlots.Length)
            throw new InvalidDataException("Expected three slots per removal.");
        return source with { MaterialAuthority = authority with { KnownSlots = known } };
    }

    private static string Replay(FireSimSnapshot source, ComputeShader shader, ITimberbornWindProvider wind, int root)
    {
        var clone = UnityEngine.Object.Instantiate(shader);
        try
        {
            using var sim = TimberbornComputeFireSimulator.CreateFromSnapshot(source, clone,
                NullTimberbornFireLogSink.Instance, wind);
            int peak = 0, firstSpread = 0, lastFlame = 0, flameSteps = 0;
            int layer = source.Grid.Width * source.Grid.Height;
            var reached = new HashSet<int>();
            var flames = new HashSet<int>();
            sim.RegisterChange(new FireSimChange(root, Ignite: true));
            for (int age = 1; age <= 60; age++)
            {
                var step = sim.Tick();
                if (step.Tick != source.Tick + age) throw new InvalidDataException("Missing fire tick.");
                foreach (var change in step.Deltas)
                {
                    int i = change.CellIndex;
                    if (PackedCell.BurningLevel(change.NewCell) == 0) { flames.Remove(i); continue; }
                    if (firstSpread == 0 && root % layer != i % layer) firstSpread = age;
                    reached.Add(i);
                    flames.Add(i);
                }
                if (age == 1 && !flames.Contains(root)) throw new InvalidDataException("No opening spark.");
                flameSteps += flames.Count;
                peak = Math.Max(peak, flames.Count);
                if (flames.Count > 0) lastFlame = age;
            }

            var cells = sim.ReadFireCells();
            int spent = 0;
            var lost = new HashSet<int>();
            for (int i = 0; i < source.Cells.Length; i++)
            {
                if (flames.Contains(i) != (PackedCell.BurningLevel(cells[i]) != 0))
                    throw new InvalidDataException("Final read disagrees with flame deltas.");
                int amount = PackedCell.Fuel(source.Cells[i]) - PackedCell.Fuel(cells[i]);
                if (amount > 0) lost.Add(i % layer);
                spent += amount;
            }
            int columns = reached.Select(i => i % layer).Distinct().Count();
            return $"{firstSpread},{peak},{lastFlame},{flameSteps},{flames.Count},{spent},{reached.Count},{columns},{lost.Count}";
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); }
    }
}
