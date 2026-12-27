using Wildfire.Core;
using Wildfire.Timberborn.Persistence;
using F = Wildfire.Timberborn.Tests.OwnedConsequenceBatchTests.Fixture;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedBurnOriginsTests
{
    [Fact]
    public void QuietRebuildsDoNotCopyEveryOwnerIntoAnotherIndex()
    {
        var f = new F();
        var building = f.Consumer.CaptureHistory().Owners.Single(o => o.Family == NativeBurnTargetFamily.Structure);
        var history = new TimberbornOwnedConsequenceSnapshot(Enumerable.Range(1, 4096).Select(i =>
            new OwnedConsequenceOwner(new Guid(i, 0, 0, new byte[8]), building.Family, building.Retention, building.Profile)),
            [], []);

        TimberbornOwnedBurnBatch Restore()
        {
            var origins = new TimberbornOwnedBurnOrigins(f.Registry);
            origins.Restore(history, f.Native);
            return origins.Resolve([new CellDelta(0, 0, 1)]);
        }

        Restore();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var batch = Restore();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1, batch.UnownedCount);
        Assert.Empty(batch.Decisions);
        Assert.True(bytes < history.Owners.Count * IntPtr.Size, $"Quiet restore allocated {bytes} bytes");
    }

    [Fact]
    public void RestoreValidatesRetirementsAndRejectsReplacementBeforeAnyLookup()
    {
        var f = new F(inventoryWitness: false);
        var id = f.Registrations[0].EntityId;
        f.Native.Live.Remove(id);
        Assert.True(f.Consumer.RetireNativeOwner(id));
        var history = f.Consumer.CaptureHistory();
        var origins = new TimberbornOwnedBurnOrigins(f.Registry);

        f.Native.Live.Add(id);
        Assert.Throws<ArgumentException>(() => origins.Restore(history, f.Native));
        f.Native.Live.Remove(id);
        origins.Restore(history, f.Native);
        Assert.Throws<InvalidOperationException>(() => origins.Restore(history, f.Native));
        Assert.True(origins.IsRetired(id));
    }

    [Fact]
    public void RegisteringAfterRestoreRetainsEveryBindingIncludingRetirements()
    {
        var f = new F(inventoryWitness: false);
        var retired = f.Registrations[0];
        f.Native.Live.Remove(retired.EntityId);
        Assert.True(f.Consumer.RetireNativeOwner(retired.EntityId));
        var history = f.Consumer.CaptureHistory();
        var origins = new TimberbornOwnedBurnOrigins(f.Registry);
        origins.Restore(history, f.Native);
        var live = history.Owners.First(o => o.Retention == OwnedBodyRetention.RetainedBody);
        origins.Register(live.EntityId, live.Family, live.TargetKey);
        Assert.True(origins.IsRetired(retired.EntityId));
        Assert.False(origins.IsRetired(live.EntityId));
        Assert.Equal(history.Owners.Count, origins.Capture(f.Damage).Length);
        Assert.True(origins.MatchesAccounting(history.Owners, f.Damage));
        var decision = Assert.Single(origins.Resolve([f.Delta(live.EntityId, 1)]).Decisions);
        Assert.Equal(live.TargetKey, decision.TargetKey);
    }
}
