namespace Wildfire.Core.Tests;

public class WaterPickupSearchTests
{
    [Fact]
    public void ALongDetourLosesToAFartherShoreEvenWhenItIsCheckedFirst()
    {
        var inlets = new[] { "near", "across", "blocked", "far" };
        var checkedSources = new List<string>();
        var order = WaterPickupSearch.ByDistance(inlets,
            s => s switch { "near" => 4, "blocked" => 6, "across" => 7, _ => 32 },
            s =>
            {
                checkedSources.Add(s);
                return s switch { "near" => 25, "across" => 9, "blocked" => null, _ => 33 };
            });
        using var paths = order.GetEnumerator();
        Assert.True(paths.MoveNext());
        Assert.Equal("across", paths.Current);
        Assert.Equal(new[] { "near", "blocked", "across" }, checkedSources);
        Assert.True(paths.MoveNext());
        Assert.Equal("near", paths.Current);
        Assert.DoesNotContain("far", checkedSources);
    }

    [Fact]
    public void RankingMatchesExhaustiveSearchIncludingTiesAndUnreachableIntakes()
    {
        var random = new Random(267);
        for (int n = 0; n < 128; n++)
        {
            var sources = Enumerable.Range(0, n)
                .Select(i => (i, direct: random.Next(12), detour: random.Next(-1, 8))).ToArray();
            var expected = sources.Where(s => s.detour >= 0).OrderBy(s => s.direct + s.detour).ToArray();
            var actual = WaterPickupSearch.ByDistance(sources, s => s.direct,
                s => s.detour < 0 ? null : s.direct + s.detour).ToArray();
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void InvalidMeasurementsAreExcluded()
    {
        double[] bad = [double.NaN, -1, double.PositiveInfinity];
        Assert.Empty(WaterPickupSearch.ByDistance(bad, _ => 0, value => value));
    }
}
