using System.Globalization;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Batch editor only. Branch at ignition with fresh buffers for every case.
// Each study supplies the recorded wind and its own explicit interventions.
public static class NativeBench
{
    internal sealed class Wind(FireSimWind value) : ITimberbornWindProvider
    {
        public FireSimWind CurrentWind => value;
    }

    public static void Run()
    {
        var path = Environment.GetEnvironmentVariable("NATIVE_OUTPUT");
        string FileAt(string name) => Path.Combine(path, name);
        var bundle = AssetBundle.LoadFromFile(Environment.GetEnvironmentVariable("COMPUTE_BUNDLE"));
        if (!bundle) throw new InvalidDataException("Cannot open compute bundle.");
        try
        {
            var shader = bundle.LoadAllAssets<ComputeShader>().Single(s => s.name == "FireSim");
            using var output = new StreamWriter(new FileStream(FileAt("results.csv"), FileMode.CreateNew));
            if (File.Exists(FileAt("airflow-seeds")))
                Airflow.Compare(path, shader, output);
            else if (File.Exists(FileAt("ridge-seeds")))
                Ridge.Compare(path, shader, output);
            else if (File.Exists(FileAt("firebreak-seeds")))
                Firebreak.Compare(path, shader, output);
            else
                CompareThrows(path, shader, output);
            Debug.Log("CONTAINMENT complete");
        }
        finally { bundle.Unload(true); }
    }

    internal static FireSimSnapshot ReadField(string file) =>
        TimberbornWildfirePersistenceCodec.Decode(File.ReadAllText(file)).OwnedMaterial.CaptureSimulation();

    internal static ITimberbornWindProvider ReadWind(string file)
    {
        var direction = File.ReadAllText(file).Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        return new Wind(new FireSimWind(direction[0], -direction[1], direction[2]).Normalized());
    }

    private static void CompareThrows(string path, ComputeShader shader, TextWriter output)
    {
        string FileAt(string name) => Path.Combine(path, name);
        var snapshot = ReadField(FileAt("field"));
        var wind = ReadWind(FileAt("wind"));
        output.WriteLine("seed,case,applied,firstSpread,peak,lastFlame,flameSteps,remaining,spent,reached");
        foreach (var row in File.ReadLines(FileAt("plan")))
        {
            var fields = row.Split(' ');
            uint seed = uint.Parse(fields[0]);
            string name = fields[1];
            int last = int.Parse(fields[2]);
            var hits = fields.Skip(3).Select(item => item.Split(':'))
                .ToDictionary(hit => int.Parse(hit[0]), hit => new Throw(hit[1]));
            using var trace = seed == snapshot.Seed
                ? new StreamWriter(new FileStream(FileAt($"hot-{name}.txt"), FileMode.CreateNew)) : null;
            Replay(snapshot with { Seed = seed }, shader, wind, hits, last, out string result, trace);
            output.WriteLine($"{seed},{name},{result}");
            output.Flush();
        }
    }

    private static void Replay(FireSimSnapshot source, ComputeShader shader, ITimberbornWindProvider wind, Dictionary<int, Throw> hits,
        int last, out string result, TextWriter trace)
    {
        var clone = UnityEngine.Object.Instantiate(shader);
        try
        {
            using var sim = TimberbornComputeFireSimulator.CreateFromSnapshot(source, clone,
                NullTimberbornFireLogSink.Instance, wind);
            int applied = 0, peak = 0, firstSpread = 0, lastFlame = 0, flameSteps = 0, remaining = 0;
            var reached = new HashSet<int>();
            IReadOnlyList<ushort> cells = source.Cells;
            for (int age = 1; age <= last; age++)
            {
                int target = hits.TryGetValue(age, out var dose) ? dose.Target(sim, cells) : -1;
                bool hit = target >= 0;
                int before = applied;
                var step = hit ? sim.TryTickWithInput(new FireSimChange(target, AddWater: 3), () => applied++) : sim.Tick();
                if (step?.Tick != source.Tick + age || applied != before + (hit ? 1 : 0))
                    throw new InvalidDataException("Missing step or dose.");
                cells = sim.ReadFireCells();
                remaining = 0;
                trace?.Write(age);
                for (int i = 0; i < cells.Count; i++)
                {
                    var word = cells[i];
                    if ((word & 0xe0f0) == 0) continue;
                    trace?.Write($" {i}:{word}");
                    if (PackedCell.BurningLevel(word) == 0) continue;
                    if (firstSpread == 0 && PackedCell.BurningLevel(source.Cells[i]) == 0) firstSpread = age;
                    reached.Add(i);
                    remaining++;
                }
                trace?.WriteLine();
                flameSteps += remaining;
                if (remaining > 0) lastFlame = age;
                peak = Math.Max(peak, remaining);
            }
            int spent = 0;
            for (int i = 0; i < cells.Count; i++) spent += PackedCell.Fuel(source.Cells[i]) - PackedCell.Fuel(cells[i]);
            result = $"{applied},{firstSpread},{peak},{lastFlame},{flameSteps},{remaining},{spent},{reached.Count}";
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); }
    }
}
