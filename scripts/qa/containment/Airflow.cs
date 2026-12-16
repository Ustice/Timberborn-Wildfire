using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Private design experiment. Test fans and mist before the ordinary GPU step.
// No player commands compete with the experiment for these cells.
internal static class Airflow
{
    private const int Length = 8;
    private const int Steps = 10;
    private enum Method { Off, NearLow, FarLow, NearHigh, FarHigh, Water, Mist }

    // Six road tiles with an open space at each end, sampled at head height.
    private readonly struct Street(bool hot)
    {
        private readonly int _x = hot ? 36 : 19;
        private readonly int _y = hot ? 18 : 23;
        private readonly int _z = hot ? 4 : 3;
        internal WalkPoint Feet(int offset) => new(_x, _y + offset, _z);
        internal int Road(int offset) => _x + 50 * (_y + offset + 50 * _z);
        internal int Head(int offset) => Road(offset) + 2500;
    }

    internal static void Compare(string folder, ComputeShader shader, TextWriter output)
    {
        string FileAt(string name) => Path.Combine(folder, name);
        var field = NativeBench.ReadField(FileAt("field"));
        var wind = NativeBench.ReadWind(FileAt("wind"));
        if (field.PendingChanges.Length != 0 || field.Grid != new FireGrid(50, 50, 33) || field.Tick != 16420)
            throw new InvalidDataException("Expected the paused drought field with no pending edits.");
        var paths = File.ReadLines(FileAt("paths")).Select(int.Parse)
            .Select(i => field.Grid.FromIndex(i)).Select(c => new WalkPoint(c.X, c.Y, c.Z)).ToArray();
        var seeds = new[] { field.Seed }.Concat(File.ReadLines(FileAt("airflow-seeds")).Select(uint.Parse)).ToArray();
        output.WriteLine("seed,scenario,method,moved,dose,unsafeAir,blocked,clearSteps,near,far,tainted," +
            "taintedEnds,allClear,networkBlocked,flameSteps,wetBands,captured,ash,taintedAsh,heat");
        foreach (string scenario in new[] { "hot", "clean", "toxic", "cleanReverse", "toxicReverse" })
        {
            var road = new Street(scenario == "hot");
            var start = FireSimSnapshotValidation.ValidateAndClone(field);
            for (int j = 0; j < Length; j++)
                if (PackedCell.Terrain(start.Cells[road.Head(j)]) != 0)
                    throw new InvalidDataException("Blocked street.");
            if (scenario != "hot")
            {
                // A controlled puff on another, cold street in the same save.
                int cell = road.Head(scenario.EndsWith("Reverse", StringComparison.Ordinal) ? 5 : 2);
                var air = WildfireTransportFieldState.Unpack(start.TransportFields[cell]);
                if (air.Smoke != 0) throw new InvalidDataException("Expected clear air.");
                start.TransportFields[cell] = (air with
                {
                    Smoke = 7, SmokeContamination = (byte)(scenario.StartsWith("toxic", StringComparison.Ordinal) ? 7 : 0)
                }).Pack();
            }
            foreach (uint seed in seeds)
            foreach (Method method in Enum.GetValues(typeof(Method)))
            {
                var score = Replay(shader, wind, start with { Seed = seed }, road, method, paths);
                output.WriteLine($"{seed},{scenario},{method},{score}");
            }
            output.Flush();
        }
    }

    private static Score Replay(ComputeShader shader, ITimberbornWindProvider wind,
        FireSimSnapshot start, Street road, Method method, WalkPoint[] paths)
    {
        var clone = UnityEngine.Object.Instantiate(shader);
        try
        {
            using var sim = TimberbornComputeFireSimulator.CreateFromSnapshot(start, clone,
                NullTimberbornFireLogSink.Instance, wind);
            IReadOnlyList<ushort> cells = start.Cells;
            IReadOnlyList<uint> air = start.TransportFields;
            int flames = start.Cells.Count(cell => PackedCell.BurningLevel(cell) > 0);
            int flow = method switch
            {
                Method.NearLow => -2,
                Method.FarLow => 2,
                Method.NearHigh => -7,
                Method.FarHigh => 7,
                _ => 0
            };
            var score = new Score();
            for (int age = 1; age <= Steps; age++)
            {
                if (flow != 0) score.Moved += Push(road, cells, air, flow, sim.RegisterChange);
                if ((method is Method.Mist or Method.Water) && (age - 1) % 3 == 0)
                    Mist(road, cells, air, sim.RegisterChange, score, method == Method.Mist);
                var result = sim.Tick();
                if (result.Tick != start.Tick + age) throw new InvalidDataException("Missing step.");
                foreach (var change in result.Deltas)
                {
                    if (PackedCell.BurningLevel(change.OldCell) > 0) flames--;
                    if (PackedCell.BurningLevel(change.NewCell) > 0) flames++;
                }
                score.FlameSteps += flames;
                if (!sim.TryObserveSettledField(out cells, out air))
                {
                    cells = sim.ReadFireCells();
                    air = sim.ReadTransportFields();
                }
                score.Observe(road, new WalkHazards(start.Grid, cells, air), air, paths);
                for (int j = 1; j < Length - 1; j++)
                    score.Heat += Math.Max(PackedCell.Heat(cells[road.Head(j)]), PackedCell.Heat(cells[road.Road(j)]));
            }
            return score;
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); }
    }

    // Walk back from the outlet. A parcel may travel at most one tile per
    // pulse. Stop the jet at an obstruction and leave unlike grades unmixed.
    private static int Push(Street road, IReadOnlyList<ushort> cells, IReadOnlyList<uint> air,
        int flow, Action<FireSimChange> send)
    {
        Span<int> density = stackalloc int[Length];
        Span<int> taint = stackalloc int[Length];
        int mass = 0, pollution = 0;
        for (int j = 0; j < Length; j++)
        {
            var gas = WildfireTransportFieldState.Unpack(air[road.Head(j)]);
            density[j] = gas.Smoke;
            taint[j] = gas.SmokeContamination;
            mass += density[j];
            pollution += density[j] * taint[j];
        }

        int step = Math.Sign(flow);
        int start = step > 0 ? 1 : Length - 2;
        int last = step > 0 ? Length - 1 : 0;
        int end = start, moved = 0;
        while (end != last && PackedCell.Terrain(cells[road.Head(end)]) == 0) end += step;
        for (int dst = end; dst != start; dst -= step)
        {
            if (PackedCell.Terrain(cells[road.Head(dst)]) != 0) continue;
            int src = dst - step;
            if (density[dst] != 0 && taint[src] != taint[dst]) continue;
            int amount = Math.Min(Math.Abs(flow), Math.Min(7 - density[dst], density[src]));
            if (amount == 0) continue;
            moved += amount;
            density[dst] += amount;
            density[src] -= amount;
            taint[dst] = taint[src];
            if (density[src] == 0) taint[src] = 0;
        }
        for (int j = 0; j < Length; j++)
        {
            int i = road.Head(j);
            var gas = WildfireTransportFieldState.Unpack(air[i]);
            mass -= density[j];
            pollution -= density[j] * taint[j];
            if (gas.Smoke != density[j] || gas.SmokeContamination != taint[j])
                send(new FireSimChange(i, SetSmoke: (byte)density[j], SetSmokeContamination: (byte)taint[j]));
        }
        if (mass != 0 || pollution != 0) throw new InvalidDataException("Unbalanced fan pulse.");
        return moved;
    }

    // Hypothetical mist pulse. Wet both levels, and precipitate two density
    // bands into one ash unit only if the landing surface can keep its grade.
    // Water payment and staffing are deliberately outside this field study.
    private static void Mist(Street road, IReadOnlyList<ushort> cells, IReadOnlyList<uint> air,
        Action<FireSimChange> send, Score score, bool precipitate)
    {
        for (int j = 1; j < Length - 1; j++)
        {
            int lower = road.Road(j), upper = road.Head(j);
            if (PackedCell.Terrain(cells[lower]) == 0 || PackedCell.Terrain(cells[upper]) != 0)
                throw new InvalidDataException("Expected a path with open air above it.");
            var floor = WildfireTransportFieldState.Unpack(air[lower]);
            var cloud = WildfireTransportFieldState.Unpack(air[upper]);
            bool capture = precipitate && cloud.Smoke >= 2 && floor.Ash < 3 &&
                (floor.Ash == 0 || floor.AshContamination == cloud.SmokeContamination);
            if (PackedCell.Water(cells[lower]) < 3) score.WetBands++;
            if (PackedCell.Water(cells[upper]) < 3) score.WetBands++;
            if (!capture)
            {
                send(new FireSimChange(lower, AddWater: 1));
                send(new FireSimChange(upper, AddWater: 1));
                continue;
            }
            score.Captured++;
            send(new FireSimChange(lower, AddWater: 1, AddAsh: 1, SetAshContamination: cloud.SmokeContamination));
            send(new FireSimChange(upper, AddWater: 1, SetSmoke: (byte)(cloud.Smoke - 2),
                SetSmokeContamination: cloud.Smoke == 2 ? (byte)0 : cloud.SmokeContamination));
        }
    }

    private sealed class Score
    {
        public int Moved, FlameSteps, WetBands, Captured, Heat;
        private int _ash, _taintedAsh;
        private int _dose, _unsafeAir, _blocked, _clearSteps, _near, _far, _tainted, _taintedEnds;

        private int _allClear, _networkBlocked;

        internal void Observe(Street road, WalkHazards field, IReadOnlyList<uint> air, WalkPoint[] paths)
        {
            foreach (var path in paths)
                if (field.Risk(path) >= 2) _networkBlocked++;
            _ash = _taintedAsh = 0;
            bool clear = true, endsClear = true;
            for (int j = 0; j < Length; j++)
            {
                var floor = WildfireTransportFieldState.Unpack(air[road.Road(j)]);
                _ash += floor.Ash;
                if (floor.AshContamination > 0) _taintedAsh += floor.Ash;
                var sample = WildfireTransportFieldState.Unpack(air[road.Head(j)]);
                bool toxic = sample.SmokeContamination > 0;
                bool hazard = toxic || sample.Smoke >= 3;
                if (j == 0 || j == Length - 1)
                {
                    if (field.Risk(road.Feet(j)) >= 2) endsClear = false;
                    if (toxic) _taintedEnds++;
                    if (hazard && j == 0) _near++;
                    if (hazard && j != 0) _far++;
                    continue;
                }
                _dose += sample.Smoke;
                if (hazard) _unsafeAir++;
                if (toxic) _tainted++;
                if (field.Risk(road.Feet(j)) < 2) continue;
                _blocked++;
                clear = false;
            }
            if (clear) _clearSteps++;
            if (clear && endsClear) _allClear++;
        }

        public override string ToString() =>
            $"{Moved},{_dose},{_unsafeAir},{_blocked},{_clearSteps},{_near},{_far},{_tainted}," +
            $"{_taintedEnds},{_allClear},{_networkBlocked},{FlameSteps}," +
            $"{WetBands},{Captured},{_ash},{_taintedAsh},{Heat}";
    }
}
