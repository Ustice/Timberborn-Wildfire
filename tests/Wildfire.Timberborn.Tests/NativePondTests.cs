namespace Wildfire.Timberborn.Tests;

public sealed class NativePondTests
{
    private static readonly int[] Basin = NativeMoistureTests.Pond;
    private static readonly int[] Walls = [267, 268, 269, 298, 302, 330, 334, 363, 364, 365];
    private static string? Output => Environment.GetEnvironmentVariable("WILDFIRE_POND_TRACE");

    [Fact]
    public void SixCellReleaseFollowsTheRecordedPond()
    {
        var run = Simulate("instant", [], true);
        Assert.Equal(6, run[1].Volume);
        Assert.Equal(3, run[2].Wet);
        Assert.Equal(90, run[14].Wet);
        Assert.Equal(90, run[^1].Wet);
        Assert.Equal(5.99243950843811, run[10].Volume);
        Assert.InRange(Math.Abs(run[790].Volume - 5.290347456932068), 0, 0.00001);
    }

    [Fact]
    public void DelayingTheFirstDeliveryDelaysTheFirstWetRoot()
    {
        var dry = Simulate("dry", [], false);
        Assert.All(dry, row => Assert.Equal((0d, 0), row));
        // A one-unit bucket is delivered at the end of tick 16. It is
        // queued for the next water step and can reach soil one tick later.
        var single = Simulate("single", [16], false);
        Assert.Equal((0d, 0), single[16]);
        Assert.Equal(((double).2f, 0), single[17]);
        Assert.True(single[18].Wet > 0);
        Assert.Equal(48, single.Max(row => row.Wet));
        Assert.Equal((0d, 0), single[^1]);
    }

    [Fact]
    public void CentralOutletReachesMoreRootsButDriesEarlier()
    {
        var corner = Simulate(null, [27], false);
        var middle = Simulate(null, [27], false, 1);
        Assert.Equal(corner[28], middle[28]);
        Assert.Equal(48, corner.Max(row => row.Wet));
        Assert.Equal(57, middle.Max(row => row.Wet));
        Assert.True(corner[180].Volume > 0);
        Assert.Equal(0, middle[180].Volume);
        Assert.Equal((0d, 0), middle[^1]);
        Assert.Equal((0d, 0), corner[^1]);
    }

    [Fact]
    public void DeliveryStreamSustainsThePond()
    {
        // A pass every ten ticks after startup, 30 units in all.
        var run = Simulate("steady", Enumerable.Range(0, 30).Select(t => 16 + 10 * t).ToArray(), false);
        Assert.Equal(90, run[41].Wet);
        Assert.Equal(90, run[^1].Wet);
        Assert.True(run[^1].Volume is > 5 and < 6);
        if (Output is not null) ExportCourses(Output);
    }

    private static void ExportCourses(string folder)
    {
        var seen = new HashSet<string>();
        foreach (var row in File.ReadLines(Path.Combine(folder, "arrivals.csv")))
        {
            var cells = row.Split(',');
            if (cells[0] != "23") continue;
            string name = cells[1];
            Assert.Contains(name, new[] { "hands0", "hands1", "hands2", "bucket0", "bucket1", "bucket2" });
            Assert.True(seen.Add(name));
            int[] arrivals = cells.Skip(2).Select(int.Parse).ToArray();
            Assert.Equal(30, arrivals.Length);
            Assert.Equal(arrivals.Distinct().Order(), arrivals);
            Assert.InRange(arrivals[0], 1, 798);
            Assert.InRange(arrivals[^1], 1, 798);
            var run = Simulate(name, arrivals, false);
            Assert.Equal((0d, 0), run[arrivals[0]]);
            Assert.True(run[^1].Volume is > 4 and <= 6);
        }
        Assert.Equal(6, seen.Count);
        var requests = Path.Combine(folder, "plans.csv");
        if (!File.Exists(requests)) return;
        int plan = 0;
        foreach (var row in File.ReadLines(requests))
        {
            // One line per trial. Every arrival is relative to the start
            // of the same wind replay, not to the previous water delivery.
            var parts = row.Split(':');
            Assert.InRange(parts.Length, 1, 2);
            int outlet = parts.Length == 2 ? int.Parse(parts[0]) : 0;
            Assert.InRange(outlet, 0, Basin.Length - 1);
            var arrivals = parts[^1].Split(',').Select(int.Parse).ToArray();
            Assert.InRange(arrivals.Length, 1, 30);
            Assert.Equal(arrivals.Distinct().Order(), arrivals);
            Assert.InRange(arrivals[0], 1, 798);
            Assert.InRange(arrivals[^1], 1, 798);
            Simulate("plan" + plan++, arrivals, false, outlet);
        }
    }

    private static (double Volume, int Wet)[] Simulate(string? name, int[] arrivals, bool instant, int outlet = 0)
    {
        var (heights, pines) = NativeMoistureTests.Forest();
        var floors = (int[])heights.Clone();
        foreach (int i in Walls) floors[i] = 5;
        var pond = new NativeWaterPatch(32, floors);
        var soil = new NativeMoisturePatch(32, heights);
        var records = new (double, int)[801];
        using var trace = new Trace(name);
        if (instant) foreach (var tile in Basin) pond.Add(tile, 1);
        int delivered = instant ? 30 : 0;
        for (int t = 0; t <= 800; t++)
        {
            if (t > 0)
            {
                if (!instant && delivered < arrivals.Length && arrivals[delivered] == t - 1)
                {
                    pond.Add(Basin[outlet], .2f);
                    delivered++;
                }
                // Both tasks read the previous snapshot. Publish the new
                // water only after both task graphs have completed.
                pond.Step(soil);
                soil.Step();
                foreach (int i in Basin) soil.Water(i, pond.Depth(i));
            }
            int moist = pines.Count(i => soil.Moisture(i) > 0);
            double water = Basin.Sum(i => (double)pond.Depth(i));
            Assert.InRange(water, 0, delivered * .2 + 0.00001);
            records[t] = (water, moist);
            trace.Record(t, pond, soil, pines, water, moist);
        }
        Assert.Equal(instant ? 30 : arrivals.Length, delivered);
        foreach (int i in Enumerable.Range(0, heights.Length).Except(Basin)) Assert.Equal(0, pond.Depth(i));
        return records;
    }
    // Replay input intentionally covers every originally living root.
    // The fire owns subsequent mortality and ignores exhausted fuel.
    private sealed class Trace : IDisposable
    {
        private readonly StreamWriter? roots, log, strength;
        private readonly HashSet<int> wet = new();

        internal Trace(string? name)
        {
            if (name is null || Output is not string folder) return;
            var output = Directory.CreateDirectory(Path.Combine(folder, name)).FullName;
            StreamWriter Open(string file) => new(new FileStream(Path.Combine(output, file), FileMode.CreateNew));
            log = Open("pond.csv");
            roots = Open("roots.csv");
            strength = Open("strength.csv");
            roots.WriteLine("step,tile,alive,moist,soil");
            log.WriteLine("tick,water,wet,x11y9,x12y9,x13y9,x11y10,x12y10,x13y10");
        }
        internal void Record(int tick, NativeWaterPatch pond, NativeMoisturePatch soil, int[] pines, double water, int moist)
        {
            if (log == null || roots == null) return;
            if (tick == 0) strength!.WriteLine(string.Join(",", pines));
            strength!.WriteLine(string.Join(",", pines.Select(i => soil.Moisture(i).ToString("R", System.Globalization.CultureInfo.InvariantCulture))));
            foreach (int i in pines)
            {
                bool now = soil.Moisture(i) > 0;
                bool changed = now ? wet.Add(i) : wet.Remove(i);
                if (tick < 800 && (tick == 0 || changed)) roots.WriteLine($"{tick * 4},{i},True,{now},{now}");
            }
            Assert.Equal(moist, wet.Count);
            log.Write(FormattableString.Invariant($"{tick},{water:R},{moist}"));
            foreach (int i in Basin) log.Write(FormattableString.Invariant($",{pond.Depth(i):R}"));
            log.WriteLine();
        }
        public void Dispose()
        {
            log?.Dispose();
            strength?.Dispose();
            roots?.Dispose();
        }
    }
}
