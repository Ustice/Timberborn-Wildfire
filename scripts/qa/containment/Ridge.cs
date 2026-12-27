using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// One dense dry stand. Keep the spark and the 28 trees at x >= 8 fixed.
// Only the pines and ground elevation in columns 6 and 7 may change.
internal static class Ridge
{
    private static readonly FireGrid Grid = new(16, 13, 9);
    private static readonly int Root = Grid.ToIndex(5, 6, 1);

    private static readonly (int Width, int Height, bool KeepPine)[] Layouts =
    [
        (0, 0, false), (1, 0, false), (1, 0, true), (1, 1, false),
        (1, 3, false), (1, 5, false), (2, 0, false), (2, 3, false)
    ];

    internal static void Compare(string folder, ComputeShader shader, TextWriter output)
    {
        IgnitionResistance.Check(shader);
        var seeds = File.ReadAllLines(Path.Combine(folder, "ridge-seeds")).Select(uint.Parse).ToArray();
        output.WriteLine("width,height,keepPine,wind,seed,crossing,smoke,spent,still,firstBase,firstCrown");
        foreach (var (width, height, keepPine) in Layouts)
        {
            var source = Stand(width, height, keepPine);
            foreach (int strength in new[] { 0, 28, 50, 100 })
            foreach (uint seed in seeds)
            {
                var wind = new NativeBench.Wind(new FireSimWind(1, 0, strength * .01f).Normalized());
                var copy = UnityEngine.Object.Instantiate(shader);
                try
                {
                    int farEdge = Math.Max(7, 6 + width);
                    var result = Burn(source with { Seed = seed }, copy, wind, farEdge);
                    output.WriteLine($"{width},{height},{(keepPine ? 1 : 0)},{strength},{seed},{result}");
                }
                finally { UnityEngine.Object.DestroyImmediate(copy); }
            }
        }
    }

    private static FireSimSnapshot Stand(int width, int height, bool keepPine)
    {
        bool InStrip(int x) => x >= 6 && x < 6 + width;
        var land = new List<int>();
        var soil = new List<TimberbornSurfaceSoilSample>();
        for (int x = 0; x < Grid.Width; x++)
        for (int y = 0; y < Grid.Height; y++)
        {
            int floor = InStrip(x) ? 1 + height : 1;
            for (int z = 0; z < floor; z++) land.Add(Grid.ToIndex(x, y, z));
            // Even dry exposed soil has a material class that affects heat exchange.
            soil.Add(new(Grid.ToIndex(x, y, floor), 0, 0, false, false));
        }

        var environment = TimberbornInitialEnvironmentProjection.Project(new(Grid, land, soil, []));
        var registry = new TimberbornNativeMaterialRegistry(environment.MaterialBaseline);
        var pines = new List<TimberbornMaterialProjection>();
        var parts = new[] { TimberbornMaterialPart.Tree("Pine") };
        for (int x = 2; x <= 11; x++)
        for (int y = 3; y <= 9; y++)
        {
            if (InStrip(x) && (!keepPine || y != 6)) continue;
            var id = new Guid(Grid.ToIndex(x, y, 1), 0, 0, new byte[8]);
            pines.Add(new(id, new[] { Slot(x, y, 1), Slot(x, y, 2), Slot(x, y, 3) }, parts));
        }
        registry.Reconcile(pines, []);
        var plan = new TimberbornInitialOwnedPlan([], FireSimParameters.Default, 0);
        var source = TimberbornInitialSimulationAssembly.Build(registry, environment, plan);
        var spark = new IgnitionFootprint(Guid.Empty, BaseLevel: 1, [Root, Grid.ToIndex(5, 6, 2), Grid.ToIndex(5, 6, 3)]);
        var review = PlannedBurn.Inspect(Grid, source.Cells, default, [spark]);
        int linked = keepPine ? 63 : width == 0 ? 69 : 27;
        int acrossGap = width == 1 && !keepPine ? 7 : 0;
        if (review.Sites.Single().Cell != Root || review.ConnectedTiles != linked ||
            review.AcrossGapTiles != acrossGap)
            throw new InvalidDataException("Burn review disagrees with the test stand.");
        return source with { Tick = 123 };

        static TimberbornMaterialFootprintSlot Slot(int x, int y, int z) =>
            new(new(0, 0, z - 1), Grid.ToIndex(x, y, z));
    }

    private static string Burn(FireSimSnapshot source, ComputeShader shader, ITimberbornWindProvider wind, int farEdge)
    {
        using var sim = TimberbornComputeFireSimulator.CreateFromSnapshot(source, shader, NullTimberbornFireLogSink.Instance, wind);
        sim.RegisterChange(new FireSimChange(Root, Ignite: true));
        int crossing = 0, smoke = 0, firstBase = 0, firstCrown = 0;
        for (int age = 1; age <= 120; age++)
        {
            var step = sim.Tick();
            if (step.Tick != source.Tick + age) throw new InvalidDataException("Missing fire step.");
            if (age == 1 && !step.Deltas.Any(d => d.CellIndex == Root && PackedCell.BurningLevel(d.NewCell) > 0))
                throw new InvalidDataException("Missing spark.");
            foreach (var delta in step.Deltas)
            {
                if (PackedCell.BurningLevel(delta.NewCell) == 0) continue;
                var (x, _, z) = Grid.FromIndex(delta.CellIndex);
                if (x >= farEdge && crossing == 0) crossing = age;
                // Igniting a retained pine in column 6 is distinct from crossing the strip.
                if (x != 6) continue;
                if (z == 1 && firstBase == 0) firstBase = age;
                if (z > 1 && firstCrown == 0) firstCrown = age;
            }
            if (crossing == 0 && smoke == 0 && SmokeReachedStand(sim.ReadTransportFields()))
                smoke = age;
        }

        var cells = sim.ReadFireCells();
        int spent = 0, still = 0;
        for (int i = 0; i < cells.Count; i++)
        {
            if (i % Grid.Width >= 8) spent += PackedCell.Fuel(source.Cells[i]) - PackedCell.Fuel(cells[i]);
            if (PackedCell.BurningLevel(cells[i]) > 0) still++;
        }
        return $"{crossing},{smoke},{spent},{still},{firstBase},{firstCrown}";
    }

    private static bool SmokeReachedStand(IReadOnlyList<uint> air)
    {
        for (int z = 1; z < Grid.Depth; z++)
        for (int y = 0; y < Grid.Height; y++)
            if (WildfireTransportFieldState.Unpack(air[Grid.ToIndex(8, y, z)]).Smoke > 0) return true;
        return false;
    }
}
