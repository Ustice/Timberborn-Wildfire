using System.Globalization;
namespace Wildfire.Timberborn.Tests;

public sealed class NativeMoistureTests
{
    internal static readonly int[] Pond = [299, 300, 301, 331, 332, 333];

    internal static (int[] Heights, int[] Pines) Forest()
    {
        var forest = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "forest.csv")).Skip(1).Select(s => s.Split(',')).ToArray();
        var heights = forest.Select(r => int.Parse(r[2])).ToArray();
        var pines = Enumerable.Range(0, 512).Where(i => i % 32 is > 0 and < 31 && i / 32 is > 0 and < 15 &&
            float.Parse(forest[i][3], CultureInfo.InvariantCulture) > 0 && forest[i][4] == "0").ToArray();
        Assert.Equal(120, pines.Length);
        return (heights, pines);
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(1f, 1f)]
    [InlineData(0f, 0f)]
    public void NativeIrrigationMatchesRecordedForest(float contamination, float depth)
    {
        var (heights, pines) = Forest();
        var soil = new NativeMoisturePatch(32, heights);
        // First wet tick by pine in the isolated six-cell pond trial.
        // The pond appears at tick 1. The first soil update is visible at tick 2.
        int[][] arrivals = [
            [],[],
            [267, 269, 298],
            [234, 235, 236, 237, 238, 265, 266, 270, 271, 297],
            [201, 202, 203, 204, 205, 206, 207, 232, 233, 240, 264, 272, 296],
            [169, 170, 171, 172, 173, 174, 175, 200, 231, 241, 273, 295],
            [168, 176, 209],
            [138, 139, 140, 141, 142, 143, 145, 146, 178, 210, 262],
            [110, 111, 112, 113, 114, 136, 137, 147, 179, 293],
            [79, 80, 81, 82, 83, 84, 106, 107, 108, 109, 116, 148, 180, 199, 212],
            [48, 49, 50, 51, 52, 181, 213],
            [85, 117],
            [182, 214],
            [53],
            [150]
        ];
        var wet = new HashSet<int>();
        for (int tick = 0; tick <= 40; tick++)
        {
            if (tick == 1) foreach (int i in Pond) soil.Water(i, depth, contamination);
            if (tick < arrivals.Length && depth == 1 && contamination == 0) wet.UnionWith(arrivals[tick]);
            Assert.Equal(wet.Order(), pines.Where(i => soil.Moisture(i) > 0));
            soil.Step();
        }
    }
}
