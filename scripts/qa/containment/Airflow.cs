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
    private enum Method { Off, NearLow, FarLow, NearHigh, FarHigh, Water, Mist, WaterLate, MistLate, MistSensor, MistCloud }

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
        bool repeated = File.Exists(FileAt("repeat-smoke"));
        using var street = File.Exists(FileAt("crossings")) ? new StreamWriter(FileAt("street.csv")) : null;
        output.WriteLine("seed,scenario,method,moved,dose,unsafeAir,blocked,clearSteps,near,far,tainted," +
            "taintedEnds,allClear,networkBlocked,flameSteps,wetBands,captured,ash,taintedAsh,heat,emitted,longest,sprayMask");
        foreach (string scenario in new[] { "hot", "clean", "toxic", "cleanReverse", "toxicReverse" })
        {
            if (repeated && scenario == "hot") continue;
            var road = new Street(scenario == "hot");
            var start = FireSimSnapshotValidation.ValidateAndClone(field);
            for (int j = 0; j < Length; j++)
                if (PackedCell.Terrain(start.Cells[road.Head(j)]) != 0)
                    throw new InvalidDataException("Blocked street.");
            int source = scenario.EndsWith("Reverse", StringComparison.Ordinal) ? 5 : 2;
            byte grade = scenario.StartsWith("toxic", StringComparison.Ordinal) ? (byte)7 : (byte)0;
            if (!repeated && scenario != "hot")
            {
                // A controlled puff on another, cold street in the same save.
                int cell = road.Head(source);
                var air = WildfireTransportFieldState.Unpack(start.TransportFields[cell]);
                if (air.Smoke != 0) throw new InvalidDataException("Expected clear air.");
                start.TransportFields[cell] = (air with { Smoke = 7, SmokeContamination = grade }).Pack();
            }
            foreach (uint seed in seeds)
            foreach (Method method in Enum.GetValues(typeof(Method)))
            {
                if (!repeated && method is Method.MistLate or Method.WaterLate or Method.MistSensor or Method.MistCloud) continue;
                var score = Replay(shader, wind, start with { Seed = seed }, road, method, paths,
                    repeated ? new Plume(source, grade) : null, street != null);
                street?.WriteLine($"{seed},{scenario},{method},{string.Join(",", score.Transport)}");
                output.WriteLine($"{seed},{scenario},{method},{score}");
            }
            output.Flush();
        }
    }

    private sealed class Plume(int source, byte grade)
    {
        internal void Emit(Span<WildfireTransportFieldState> heads, Score score)
        {
            var cloud = heads[source];
            if (cloud.Smoke > 3 || cloud.Smoke != 0 && cloud.SmokeContamination != grade)
                throw new InvalidDataException("Cannot supply the same smoke dose to every method.");
            heads[source] = cloud with { Smoke = (byte)(cloud.Smoke + 4), SmokeContamination = grade };
            score.Emitted += 4;
        }
    }

    private static Score Replay(ComputeShader shader, ITimberbornWindProvider wind,
        FireSimSnapshot start, Street road, Method method, WalkPoint[] paths, Plume plume, bool record)
    {
        var clone = UnityEngine.Object.Instantiate(shader);
        try
        {
            using var sim = TimberbornComputeFireSimulator.CreateFromSnapshot(start, clone,
                NullTimberbornFireLogSink.Instance, wind);
            IReadOnlyList<ushort> cells = start.Cells;
            IReadOnlyList<uint> air = start.TransportFields;
            int flames = start.Cells.Count(cell => PackedCell.BurningLevel(cell) > 0);
            var score = new Score();
            var treatment = new Treatment(start.Grid, road, method, plume, score);
            int steps = plume is null ? 10 : 12;
            for (int age = 1; age <= steps; age++)
            {
                // Registering an edit invalidates the settled views. Finish
                // every read before handing the batch to the simulator.
                var changes = treatment.Plan(age, cells, air);
                foreach (var change in changes) sim.RegisterChange(change);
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
                if (record) score.Record(road, cells, air);
                score.Observe(road, new WalkHazards(start.Grid, cells, air), air, paths);
                for (int j = 1; j < Length - 1; j++)
                    score.Heat += Math.Max(PackedCell.Heat(cells[road.Head(j)]), PackedCell.Heat(cells[road.Road(j)]));
            }
            return score;
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); }
    }

    private sealed class Treatment(FireGrid grid, Street road, Method method, Plume plume, Score score)
    {
        private readonly List<FireSimChange> _edits = new(2 * Length);

        private int Flow => method switch
        {
            Method.NearLow => -2,
            Method.FarLow => 2,
            Method.NearHigh => -7,
            Method.FarHigh => 7,
            _ => 0
        };

        // The instrument sits beside the cold street. Read the completed
        // step before adding this step's plume. No native logic delay here.
        private int _nextSpray = 1;
        private readonly byte[] _capturesLeft = new byte[Length];

        private bool StartSpray(int age, IReadOnlyList<uint> air)
        {
            if (age < _nextSpray) return false;
            bool spray = method switch
            {
                Method.Water or Method.Mist => (age - 1) % 3 == 0,
                Method.WaterLate or Method.MistLate => (age - 1) % 3 == 1,
                Method.MistSensor or Method.MistCloud => LocalReadings.AirQuality(grid, air, 20, 26, 3).Smoke > 0,
                _ => false
            };
            if (!spray) return false;
            score.SprayMask |= 1 << (age - 1);
            _nextSpray = age + 3;
            // The cloud lasts through the two steps before the next
            // eligible spray. Each tile gets at most two captures in total.
            if (method == Method.MistCloud)
                for (int j = 1; j < Length - 1; j++) _capturesLeft[j] = 2;
            return true;
        }

        // Resolve the source and the intervention together. Only one final
        // change may be submitted per cell, even if a fan empties the source.
        internal List<FireSimChange> Plan(int age, IReadOnlyList<ushort> cells, IReadOnlyList<uint> air)
        {
            _edits.Clear();
            int phase = (age - 1) % 3;
            bool emit = phase == 0 && plume is not null;
            bool wet = StartSpray(age, air);
            bool lingering = method == Method.MistCloud && age < _nextSpray;
            if (!emit && Flow == 0 && !wet && !lingering) return _edits;
            Span<WildfireTransportFieldState> heads = stackalloc WildfireTransportFieldState[Length];
            for (int j = 0; j < Length; j++)
                heads[j] = WildfireTransportFieldState.Unpack(air[road.Head(j)]);
            if (emit) plume.Emit(heads, score);
            if (Flow != 0) score.Moved += Push(cells, heads);
            for (int j = 0; j < Length; j++)
            {
                int i = road.Head(j);
                bool spray = wet && j > 0 && j < Length - 1;
                if (spray || (lingering && _capturesLeft[j] > 0))
                {
                    var afterMist = Mist(road.Road(j), i, heads[j], cells, air, spray);
                    if (lingering && afterMist.Smoke < heads[j].Smoke) _capturesLeft[j]--;
                    heads[j] = afterMist;
                }
                var before = WildfireTransportFieldState.Unpack(air[i]);
                var after = heads[j];
                if (before.Smoke != after.Smoke || before.SmokeContamination != after.SmokeContamination)
                    _edits.Add(new(i, SetSmoke: after.Smoke, SetSmokeContamination: after.SmokeContamination,
                        AddWater: spray ? (byte)1 : null));
                else if (spray) _edits.Add(new(i, AddWater: 1));
            }
            return _edits;
        }

        // Work back from the outlet so a parcel travels at most one tile.
        private int Push(IReadOnlyList<ushort> cells, Span<WildfireTransportFieldState> heads)
        {
            var before = Totals(heads);
            int step = Math.Sign(Flow);
            int start = step > 0 ? 1 : Length - 2;
            int last = step > 0 ? Length - 1 : 0;
            int end = start, moved = 0;
            while (end != last && PackedCell.Terrain(cells[road.Head(end)]) == 0) end += step;
            for (int dst = end; dst != start; dst -= step)
            {
                if (PackedCell.Terrain(cells[road.Head(dst)]) != 0) continue;
                int src = dst - step;
                var inlet = heads[src];
                var outlet = heads[dst];
                if (outlet.Smoke != 0 && inlet.SmokeContamination != outlet.SmokeContamination) continue;
                int amount = Math.Min(Math.Abs(Flow), Math.Min(7 - outlet.Smoke, inlet.Smoke));
                if (amount == 0) continue;
                moved += amount;
                heads[dst] = outlet with { Smoke = (byte)(outlet.Smoke + amount), SmokeContamination = inlet.SmokeContamination };
                heads[src] = inlet with { Smoke = (byte)(inlet.Smoke - amount),
                    SmokeContamination = amount == inlet.Smoke ? (byte)0 : inlet.SmokeContamination };
            }
            if (Totals(heads) != before) throw new InvalidDataException("Unbalanced fan pulse.");
            return moved;
        }

        private static (int, int) Totals(ReadOnlySpan<WildfireTransportFieldState> heads)
        {
            int mass = 0, pollution = 0;
            foreach (var gas in heads)
            {
                mass += gas.Smoke;
                pollution += gas.Smoke * gas.SmokeContamination;
            }
            return (mass, pollution);
        }

        // Hypothetical mist pulse. Preserve grade and stop collecting on a full
        // surface. Water payment and staffing remain outside this field study.
        private WildfireTransportFieldState Mist(int lower, int upper, WildfireTransportFieldState cloud,
            IReadOnlyList<ushort> cells, IReadOnlyList<uint> air, bool spray)
        {
            if (PackedCell.Terrain(cells[lower]) == 0 || PackedCell.Terrain(cells[upper]) != 0)
                throw new InvalidDataException("Expected a path with open air above it.");
            var floor = WildfireTransportFieldState.Unpack(air[lower]);
            if (spray && PackedCell.Water(cells[lower]) < 3) score.WetBands++;
            if (spray && PackedCell.Water(cells[upper]) < 3) score.WetBands++;
            if (method is Method.Water or Method.WaterLate || cloud.Smoke < 2 || floor.Ash >= 3 ||
                floor.Ash != 0 && floor.AshContamination != cloud.SmokeContamination)
            {
                if (spray) _edits.Add(new(lower, AddWater: 1));
                return cloud;
            }
            score.Captured++;
            _edits.Add(new(lower, AddWater: spray ? (byte)1 : null, AddAsh: 1,
                SetAshContamination: cloud.SmokeContamination));
            return cloud with { Smoke = (byte)(cloud.Smoke - 2),
                SmokeContamination = cloud.Smoke == 2 ? (byte)0 : cloud.SmokeContamination };
        }
    }

    private sealed class Score
    {
        internal readonly List<uint> Transport = new();

        // Replay both layers of the ordinary path check on a cold corridor.
        // Reject the experiment if removing the rest of the map loses a hazard.
        internal void Record(Street road, IReadOnlyList<ushort> cells, IReadOnlyList<uint> air)
        {
            for (int j = 0; j < Length; j++)
            {
                Append(road.Road(j));
                Append(road.Head(j));
            }

            void Append(int index)
            {
                if (PackedCell.Heat(cells[index]) != 0 || PackedCell.BurningLevel(cells[index]) != 0)
                    throw new InvalidDataException("Street is no longer a smoke-only crossing.");
                Transport.Add(air[index]);
            }
        }

        public int SprayMask, Moved, FlameSteps, WetBands, Captured, Heat, Emitted;
        private int _ash, _taintedAsh;
        private int _dose, _unsafeAir, _blocked, _clearSteps, _near, _far, _tainted, _taintedEnds;

        private int _allClear, _networkBlocked, _run, _longest;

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
            _run = clear && endsClear ? _run + 1 : 0;
            _longest = Math.Max(_run, _longest);
        }

        public override string ToString() =>
            $"{Moved},{_dose},{_unsafeAir},{_blocked},{_clearSteps},{_near},{_far},{_tainted}," +
            $"{_taintedEnds},{_allClear},{_networkBlocked},{FlameSteps}," +
            $"{WetBands},{Captured},{_ash},{_taintedAsh},{Heat},{Emitted},{_longest},{SprayMask}";
    }
}
