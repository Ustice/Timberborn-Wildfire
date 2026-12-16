namespace Wildfire.Core.Tests;

public class WaterPickupSearchTests
{
    [Theory]
    [InlineData(30, 16, 0, true)]
    [InlineData(30, 16, 1, false)]
    [InlineData(30, 15, 0, false)]
    [InlineData(31, 16, 0, false)]
    [InlineData(31, 17, 0, true)]
    [InlineData(30, 31, 0, false)]
    [InlineData(30, 30, -1, false)]
    [InlineData(0, 0, 0, false)]
    [InlineData(30, 30, int.MaxValue, false)]
    public void EmergencyBucketLeavesHalfTheTankUnreserved(int capacity, int free, int pending, bool spare) =>
        Assert.Equal(spare, WaterPickupSearch.HasSpareBucket(capacity, free, pending));

    [Theory]
    [InlineData(.21f, 0f, true)]
    [InlineData(.1f, 0f, false)]
    [InlineData(.1f, .1f, true)]
    [InlineData(0f, .2f, true)]
    [InlineData(0f, .19999999f, false)]
    [InlineData(.19999999f, .00000001f, false)]
    [InlineData(float.NaN, 0f, false)]
    [InlineData(.2f, float.PositiveInfinity, false)]
    public void CountOnlyWaterAndExistingCleanCreditAtOneIntake(float depth, float credit, bool available)
    {
        Assert.Equal(available, WaterPickupSearch.CanFill(depth, credit, .2f));
        Assert.False(WaterPickupSearch.CanFill(depth, credit, .5f));
    }

    [Theory]
    [InlineData(.5650658f, 0f, 1, true)]
    [InlineData(.5650658f, 0f, 2, false)]
    [InlineData(.5650658f, .04f, 2, true)]
    [InlineData(.2f, .2f, 1, true)]
    [InlineData(.9f, 0f, 3, true)]
    [InlineData(.9f, 0f, 4, false)]
    [InlineData(.9f, 0f, -1, false)]
    [InlineData(.9f, 0f, int.MaxValue, false)]
    public void ANewTripMustFitAlongsideTheBucketsAlreadyExpected(float depth, float credit, int ahead, bool fits) =>
        Assert.Equal(fits, WaterPickupSearch.CanFill(depth, credit, .2f, ahead));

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
