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
        worker.Record(12, 151);
        Assert.False(worker.Deferred(10, 90));
    }
}
