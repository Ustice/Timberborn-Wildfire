using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Replay a copied fire in isolated GPU buffers. No native worker, inventory,
// terrain or weather may be changed to run a different schedule.
internal sealed class BucketReplay(FireSimSnapshot source, ComputeShader shader, ITimberbornWindProvider wind,
    Dictionary<int,int> deliveries)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);

    public static void Run(ITimberbornWindProvider wind)
    {
        var snapshot = TimberbornWildfirePersistenceCodec.Decode(File.ReadAllText(FileAt("bucket-source")))
            .OwnedMaterial.CaptureSimulation();
        var plan = File.ReadAllLines(FileAt("bucket-plan")).Select(row => row.Split(' '))
            .ToDictionary(values => int.Parse(values[0]), values => int.Parse(values[1]));
        var original = Resources.FindObjectsOfTypeAll<ComputeShader>().Single(s => s.name == "FireSim");
        Debug.Log($"BUCKET source={snapshot.Tick} wind={wind.CurrentWind} pours={plan.Count}");
        var replay = new BucketReplay(snapshot, original, wind, plan);
        replay.Play("recorded");
        replay.Play("dry");
        if (File.Exists(FileAt("burn-heat")))
        {
            foreach (var row in File.ReadAllLines(FileAt("burn-heat")))
            {
                var pair = row.Split(' ');
                uint heat = uint.Parse(pair[0]), weight = uint.Parse(pair[1]);
                var parameters = snapshot.Parameters with { FireBurnHeatBase = heat, FireFuelHeatWeight = weight };
                var candidate = snapshot with { Parameters = parameters };
                new BucketReplay(candidate, original, wind, new()).Play($"heat-{heat}-{weight}-alone");
                new BucketReplay(candidate, original, wind, plan).Play($"heat-{heat}-{weight}-crew");
            }
            Debug.Log("BUCKET finished");
            return;
        }
        if (File.Exists(FileAt("wetness")))
        {
            Debug.Log($"BUCKET penalty={snapshot.Parameters.FireWaterIgnitionPenalty} ignition={snapshot.Parameters.IgnitionPoint}");
            foreach (uint penalty in new uint[] { 2, 4, 7 })
            {
                var parameters = snapshot.Parameters with { FireWaterIgnitionPenalty = penalty };
                var trial = new BucketReplay(snapshot with { Parameters = parameters }, original, wind, plan);
                trial.Play($"wet-{penalty}");
                trial.Play($"cool-{penalty}", cool: true);
            }
            Debug.Log("BUCKET finished");
            return;
        }
        replay.Play("near");
        replay.Play("anywhere");
        int first = plan.Keys.Min();
        for (int step = 1; step <= first; step++) replay.Play($"first-{step}", step);
        Debug.Log("BUCKET finished");
    }

    private void Play(string name, int first = 0, bool cool = false)
    {
        var clone = UnityEngine.Object.Instantiate(shader);
        try
        {
            using var simulation = TimberbornComputeFireSimulator.CreateFromSnapshot(source, clone,
                NullTimberbornFireLogSink.Instance, wind);
            using var writer = new BinaryWriter(new FileStream(FileAt(name+".bin"), FileMode.CreateNew));
            using var log = new StreamWriter(new FileStream(FileAt(name+".hits"), FileMode.CreateNew));
            var bytes = new byte[source.Cells.Length * 2];
            var cells = source.Cells;
            var usedTiles = new HashSet<int>();
            Write();
            for (int step = 1; step <= 121; step++)
            {
                int hit = -1;
                if (first > 0)
                {
                    if (step == first) hit = deliveries[deliveries.Keys.Min()];
                }
                else if (name != "dry" && deliveries.TryGetValue(step, out int destination))
                    hit = name is "near" or "anywhere" ? Choose(destination, cells, usedTiles, name == "near") : destination;

                if (hit >= 0 && PackedCell.BurningLevel(cells[hit]) == 0) hit = -1;
                if (hit >= 0)
                {
                    usedTiles.Add(hit % (source.Grid.Width * source.Grid.Height));
                    log.WriteLine($"{step} {hit}");
                }
                var result = hit >= 0
                    ? simulation.TryTickWithInput(new FireSimChange(hit, AddWater: 3, SetHeat: cool ? (byte)0 : null), () => {})
                    : simulation.Tick();
                if (result?.Tick != source.Tick + step) throw new InvalidDataException("Missing bucket step");
                cells = simulation.ReadFireCells().ToArray();
                Write();
            }
            void Write()
            {
                Buffer.BlockCopy(cells, 0, bytes, 0, bytes.Length);
                writer.Write(bytes);
            }
        }
        finally { UnityEngine.Object.Destroy(clone); }
        Debug.Log($"BUCKET completed {name}");
    }

    // Optimistic upper reach. No route check. Prefer fresh columns where fuel
    // remains and heat is low. If there is no local fire, skip the delivery.
    private int Choose(int destination, ushort[] cells, HashSet<int> used, bool local)
    {
        var grid = source.Grid;
        var (x,y,z) = grid.FromIndex(destination);
        int best = -1;
        (bool Fresh, int Fuel, int Cool, int Near) rank = default;
        for (int i = 0; i < cells.Length; i++)
        {
            if (PackedCell.BurningLevel(cells[i]) == 0) continue;
            var (a,b,c) = grid.FromIndex(i);
            int horizontal = (x-a)*(x-a) + (y-b)*(y-b);
            if (local && (horizontal > 4 || Math.Abs(z-c) > 1)) continue;
            var score = (!used.Contains(i % (grid.Width * grid.Height)),
                PackedCell.Fuel(cells[i]), -PackedCell.Heat(cells[i]), -horizontal - (z-c)*(z-c));
            if (best >= 0 && rank.CompareTo(score) >= 0) continue;
            best = i;
            rank = score;
        }
        return best;
    }
}
