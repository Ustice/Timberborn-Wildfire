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

// Replay a copied fire field in isolated GPU buffers. No native worker,
// inventory, terrain or weather may be changed to run a different schedule.
internal static class BucketReplay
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
        var clone = UnityEngine.Object.Instantiate(original);
        try
        {
            using var simulation = TimberbornComputeFireSimulator.CreateFromSnapshot(snapshot, clone,
                NullTimberbornFireLogSink.Instance, wind);
            using var writer = new BinaryWriter(new FileStream(FileAt("recorded.bin"), FileMode.CreateNew));
            var bytes = new byte[snapshot.Cells.Length * 2];
            Write(snapshot.Cells);
            for (int step = 1; step <= 121; step++)
            {
                var result = plan.TryGetValue(step, out int cell)
                    ? simulation.TryTickWithInput(new FireSimChange(cell, AddWater: 3), () => {})
                    : simulation.Tick();
                if (result?.Tick != snapshot.Tick + step) throw new InvalidDataException("Missing bucket step");
                Write(simulation.ReadFireCells().ToArray());
            }
            void Write(ushort[] cells)
            {
                Buffer.BlockCopy(cells, 0, bytes, 0, bytes.Length);
                writer.Write(bytes);
            }
        }
        finally { UnityEngine.Object.Destroy(clone); }
        Debug.Log("BUCKET finished");
    }
}
