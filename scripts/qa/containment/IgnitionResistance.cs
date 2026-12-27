using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Keep each cell at the same temperature as its neighbors. Only the local
// ignition check can explain a difference on the first step.
internal static class IgnitionResistance
{
    private enum Case { Threshold, Hot, Sustained, Spark, Wet, Lost }
    private static readonly FireGrid Grid = new(65, 1, 1);

    internal static void Check(ComputeShader shader)
    {
        var roots = Enumerable.Range(0, Grid.Width).Where(x => x % 3 != 2)
            .Select(x => new Vector3Int(x, 0, 0)).ToHashSet();
        roots.Add(new(32, 0, 0));
        foreach (Case state in Enum.GetValues(typeof(Case)))
        {
            var copy = UnityEngine.Object.Instantiate(shader);
            try { CheckFirstStep(copy, roots, state); }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }
    }

    private static void CheckFirstStep(ComputeShader shader, HashSet<Vector3Int> roots, Case state)
    {
        // The normal spark contract accepts only dry, cold, unlit fuel.
        int heat = state switch { Case.Hot => 4, Case.Spark => 0, _ => 2 };
        ushort cell = PackedCell.Pack(fuel: 8, heat, flammability: 3, water: state == Case.Wet ? 3 : 0,
            terrain: 1, burningLevel: state == Case.Sustained ? 2 : 0);
        var cells = Enumerable.Repeat(cell, Grid.CellCount).ToArray();
        using var sim = new TimberbornComputeFireSimulator(Grid, cells, shader, NullTimberbornFireLogSink.Instance);
        uint seed = sim.CaptureSnapshot().Seed;
        sim.SetIgnitionResistance(roots);
        if (state == Case.Lost) sim.SetIgnitionResistance(new());
        if (state == Case.Spark)
            for (int i = 0; i < Grid.Width; i++) sim.RegisterChange(new FireSimChange(i, Ignite: true));

        var tick = sim.Tick();
        var result = sim.ReadFireCells();
        for (int i = 0; i < Grid.Width; i++)
        {
            bool delayed = state == Case.Threshold && roots.Contains(new(i, 0, 0)) &&
                (FireRandom.Hash((uint)i + 0x2165u, tick.Tick, seed) & 3u) != 0;
            bool expected = state != Case.Wet && !delayed;
            if ((PackedCell.BurningLevel(result[i]) > 0) != expected)
                throw new InvalidDataException($"Ignition resistance disagrees for {state} at {i}.");
            if (!expected && PackedCell.Fuel(result[i]) != 8)
                throw new InvalidDataException($"Unlit fuel changed for {state} at {i}.");
        }
    }
}
