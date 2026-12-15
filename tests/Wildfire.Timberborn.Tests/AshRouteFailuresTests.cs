using Wildfire.Core;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Tests;

public sealed class AshRouteFailuresTests
{
    [Fact]
    public void ABlockedCellYieldsToFartherTargetsOnlyForTheWorkerWhoTriedIt()
    {
        var worker = new AshRouteFailures();
        var other = new AshRouteFailures();
        worker.Record(10, 90);
        worker.Record(11, 91);
        int[] candidates = [10, 11, 12];
        Assert.Equal(12, candidates.First(cell => !worker.Deferred(cell, 92)));
        Assert.Equal(10, candidates.First(cell => !other.Deferred(cell, 92)));
        Assert.True(worker.Deferred(10, 150));
        Assert.False(worker.Deferred(10, 151));
        Assert.True(worker.Deferred(11, 151));
        worker.Arrived(151);
        Assert.False(worker.Deferred(10, 90));
    }

    [Fact]
    public void ABlockedHillsideCannotHideTheFarPathOrStarveOrdinaryWork()
    {
        var worker = new AshRouteFailures();
        var sites = (from x in Enumerable.Range(-6, 13)
                     from y in Enumerable.Range(1, 12)
                     select new NearbyAsh(y * 33 + x + 16, x * x + y * y, 1, 0)).ToArray();
        var ordered = sites.OrderBy(site => site.DistanceSquared).ThenBy(site => site.Index).ToArray();
        int offers = 0;
        for (int tick = 0; tick <= sites.Length; tick++)
        {
            long revision = tick * 3 / 5;
            NearbyAsh? best = null;
            foreach (var site in sites)
                if (worker.Prefer(site, best, revision)) best = site;

            var expected = ordered[tick % sites.Length];
            Assert.Equal(expected, best);
            worker.Record(expected.Index, revision);
            if (!worker.TryAlternative(expected.Index, revision)) offers++;
            Assert.Equal((tick + 1) / 2, offers);
        }
    }

    [Fact]
    public void ArrivalRestoresDistancePriorityAndMovingFlagsResetsRouteFailures()
    {
        var worker = new AshRouteFailures();
        var near = new NearbyAsh(1, 1, 1, 0);
        var far = new NearbyAsh(2, 4, 1, 0);
        worker.SearchFrom(2, 3, 4, WildfireAshQuality.Fertile);
        worker.Record(1, 0);
        Assert.False(worker.Prefer(near, null, 60));
        Assert.False(worker.Prefer(near, far, 61));
        worker.Arrived(61);
        Assert.True(worker.Prefer(near, far, 61));
        worker.Record(1, 62);
        worker.SearchFrom(2, 3, 4, WildfireAshQuality.Fertile);
        Assert.False(worker.Prefer(near, null, 63));
        worker.SearchFrom(2, 3, 5, WildfireAshQuality.Fertile);
        Assert.True(worker.Prefer(near, far, 63));
        worker.Record(1, 64);
        worker.SearchFrom(2, 3, 5, WildfireAshQuality.Tainted);
        Assert.False(worker.Deferred(1, 64));
    }
}
