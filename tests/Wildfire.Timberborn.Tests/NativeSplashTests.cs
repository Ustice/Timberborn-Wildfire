namespace Wildfire.Timberborn.Tests;

public sealed class NativeSplashTests
{
    private const int Target = 110;

    [Fact]
    public void AFirstBucketTouchesTheSparkThenSpreads()
    {
        var routes = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "crew.csv"));
        var folder = Environment.GetEnvironmentVariable("WILDFIRE_SPLASH_TRACE");
        var first = Run([27], null, 60);
        Assert.Equal(0, first[27]);
        Assert.Equal(.2f, first[28]);
        Assert.InRange(first[29], .0624f, .0625f);
        Assert.InRange(first[30], .0369f, .0371f);
        if (folder == null) return;
        int index = 0;
        foreach (int start in new[] { 11, 61, 111 })
        foreach (int limit in new[] { 1, 2, 3, 5, 10, 30 })
        foreach (string route in routes)
        {
            var ticks = route.Split(',').Skip(2).Take(limit).Select(t => start + int.Parse(t)).ToArray();
            string path = Directory.CreateDirectory(Path.Combine(folder, $"plan{index++}")).FullName;
            Run(ticks, path, 1600);
        }
    }

    [Fact]
    public void FirstBucketArrivesAfterDispatchAndTravel()
    {
        var folder = Environment.GetEnvironmentVariable("WILDFIRE_SPLASH_TIMING");
        var ticks = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "crew.csv")).First().Split(',');
        int travel = int.Parse(ticks[2]);
        Assert.Equal(16, travel);
        foreach (int delay in new[] { 0, 50 }.Concat(Enumerable.Range(20, 16).Select(n => 5*n)))
        {
            int arrival = 11 + delay + travel;
            if (folder == null && delay != 100) continue;
            string? path = folder == null ? null : Directory.CreateDirectory(Path.Combine(folder, $"delay{delay}")).FullName;
            var depth = Run([arrival], path, folder == null ? arrival + 3 : 1600);
            Assert.Equal(0, depth[arrival]);
            Assert.Equal(.2f, depth[arrival + 1]);
            Assert.InRange(depth[arrival + 2], .0624f, .0625f);
        }
    }

    // Fixed jet directed at the original spark for the whole order. The
    // adapter observes water under every tree, including initially dead wood.
    private static float[] Run(int[] arrivals, string? path, int steps)
    {
        var (heights, pines) = NativeMoistureTests.Forest();
        var flow = new NativeWaterPatch(32, heights);
        var soil = new NativeMoisturePatch(32, heights);
        var previous = new float[heights.Length];
        var wet = new bool[heights.Length];
        var history = new float[steps];
        StreamWriter? Open(string name) => path == null ? null :
            new StreamWriter(new FileStream(Path.Combine(path, name), FileMode.CreateNew));
        using var roots = Open("roots.csv");
        using var contacts = Open("contacts.csv");
        roots?.WriteLine("step,tile,alive,moist,soil");
        contacts?.WriteLine("step,tile,depth");
        int received = 0;
        double last = 0;
        for (int t = 0; t < steps; t++)
        {
            bool pour = received < arrivals.Length && arrivals[received] == t - 1;
            if (pour)
            {
                flow.Add(Target, .2f);
                received++;
            }
            if (t > 0)
            {
                flow.Step(soil);
                soil.Step();
            }
            double total = 0;
            for (int i = 0; i < heights.Length; i++)
            {
                float depth = flow.Depth(i);
                if (depth == 0 && previous[i] == 0) continue;
                Assert.True(float.IsFinite(depth) && depth >= 0);
                if (depth != previous[i])
                {
                    soil.Water(i, depth);
                    previous[i] = depth;
                }
                total += depth;
                if (depth > 0) contacts?.WriteLine(FormattableString.Invariant($"{t * 4},{i},{depth:R}"));
            }
            Assert.InRange(total, 0, last + (pour ? .2 : 0) + 1e-5);
            last = total;
            history[t] = previous[Target];
            foreach (int i in pines)
            {
                bool now = soil.Moisture(i) > 0;
                if (t == 0 || now != wet[i]) roots?.WriteLine($"{t * 4},{i},True,{now},{now}");
                wet[i] = now;
            }
        }
        Assert.Equal(arrivals.Length, received);
        return history;
    }
}
