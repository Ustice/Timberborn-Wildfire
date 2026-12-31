using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Tests;

public sealed class FireTargetSearchTests
{
    [Fact]
    public void OnlyFiniteFiresAtOrInsideTheStationBoundaryReachTheDutyCheck()
    {
        var station = new Vector3(2.5f, 3, 4.5f);
        var edge = station + new Vector3(0, 12, 16);
        var search = new FireTargetSearch { Eligible = fire => { Assert.Equal(edge, fire); return true; } };
        var result = search.Survey([(1, edge), (2, edge + Vector3.up), (3, new Vector3(float.NaN, 3, 4.5f)),
            (4, new Vector3(2.5f, float.PositiveInfinity, 4.5f))], station, station, 1, 20);
        Assert.Equal((1, edge), Assert.Single(result));
    }

    [Fact]
    public void EveryGroupMatchesStableDistanceOrderWithinTheStationSphere()
    {
        var start = new Vector3(1, 3, 6);
        var station = new Vector3(8, 3, 6);
        const int range = 6;
        var fires = Enumerable.Range(0, 17 * 13 * 7)
            .Select(i => (Index: i, Position: new Vector3(i % 17, i / 221, i / 17 % 13))).ToList();
        var expected = fires.Where(f => (f.Position - station).sqrMagnitude <= range * range)
            .OrderBy(f => (f.Position - start).sqrMagnitude).ToArray();
        var search = new FireTargetSearch();
        long revision = 1;
        foreach (var page in expected.Chunk(32))
        {
            Assert.Equal(page, search.Survey(fires, start, station, revision, range));
            Assert.Equal(page, search.Survey(fires, start, station, revision, range));
            revision++;
        }
        Assert.Equal(expected.Take(32), search.Survey(fires, start, station, revision, range));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExhaustingTheNearestGroupAfterBurnoutAdvancesOnTheNextRevision(bool repeat)
    {
        var fires = Enumerable.Range(0, 64)
            .Select(i => (Index: i, Position: new Vector3(i % 8, 0, i / 8))).ToList();
        var ordered = fires.OrderBy(f => f.Position.sqrMagnitude).Select(f => f.Index).ToArray();
        var search = new FireTargetSearch();
        IEnumerable<int> Survey(long revision) =>
            search.Survey(fires, default, default, revision, 16).Select(f => f.Index);

        fires.Add((64, new Vector3(12, 0, 0)));
        Assert.Equal(ordered[..32], Survey(1));
        Assert.Equal(ordered[32..], Survey(2));

        // The only remaining target goes out before the responder can check it.
        fires.RemoveAt(64);
        Assert.Equal(ordered[..32], Survey(3));
        if (repeat) Assert.Equal(ordered[..32], Survey(3));
        Assert.Equal(ordered[32..], Survey(4));
    }

    [Fact]
    public void AcceptingTheLastCandidateDoesNotExhaustASearch()
    {
        var fires = Enumerable.Range(0, 65).Select(i => (Index: i, Position: Vector3.right)).ToList();
        var search = new FireTargetSearch();
        IEnumerable<int> Survey(long revision, Vector3 station = default) =>
            search.Survey(fires, default, station, revision, 16).Select(f => f.Index);

        Assert.Equal(31, Survey(1).Take(32).Last());
        Assert.Equal(Enumerable.Range(0, 32), Survey(2));
        Assert.Equal(Enumerable.Range(32, 32), Survey(3));
        Assert.Equal(Enumerable.Range(0, 32), Survey(4, Vector3.right));
        fires.RemoveRange(32, 33);
        Assert.Equal(Enumerable.Range(0, 32), Survey(5, Vector3.right));
    }
}
