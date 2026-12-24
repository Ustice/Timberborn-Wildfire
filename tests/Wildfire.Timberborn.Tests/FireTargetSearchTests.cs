using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Tests;

public sealed class FireTargetSearchTests
{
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
