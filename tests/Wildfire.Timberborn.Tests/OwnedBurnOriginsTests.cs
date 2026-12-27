using Wildfire.Core;
using Wildfire.Timberborn.Persistence;
using F = Wildfire.Timberborn.Tests.OwnedConsequenceBatchTests.Fixture;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedBurnOriginsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SparseDeliveriesDoNotCopyEveryOwnerIntoAnotherIndex(bool owned)
    {
        var f = new F();
        var building = f.Consumer.CaptureHistory().Owners.Single(o => o.Family == NativeBurnTargetFamily.Structure);
        var history = new TimberbornOwnedConsequenceSnapshot(Enumerable.Range(1, 4095).Select(i =>
            new OwnedConsequenceOwner(new Guid(i, 0, 0, new byte[8]), building.Family, building.Retention, building.Profile))
            .Prepend(building), [], []);
        var delta = owned ? f.Delta(building.EntityId, 1) : new CellDelta(0, 0, 1);

        TimberbornOwnedBurnBatch Restore()
        {
            var origins = new TimberbornOwnedBurnOrigins(f.Registry);
            origins.Restore(history, f.Native);
            var result = origins.Resolve([delta]);
            foreach (var decision in result.Decisions)
                Assert.False(origins.IsRetired(decision.EntityId));
            return result;
        }

        Restore();
        long before = GC.GetAllocatedBytesForCurrentThread();
        var batch = Restore();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(owned ? 0 : 1, batch.UnownedCount);
        if (owned) Assert.Equal(building.TargetKey, Assert.Single(batch.Decisions).TargetKey);
        else Assert.Empty(batch.Decisions);
        Assert.True(bytes < history.Owners.Count * IntPtr.Size, $"Sparse restore allocated {bytes} bytes");
    }

    [Fact]
    public void SparseAndDenseBatchesAgreeOnRetiredAndMissingOwners()
    {
        var f = new F();
        var building = f.Consumer.CaptureHistory().Owners.Single(o => o.Family == NativeBurnTargetFamily.Structure);
        var retired = Enumerable.Range(1, 64).Select(i => new OwnedConsequenceOwner(
            new Guid(i, 0, 0, new byte[8]), building.Family, OwnedBodyRetention.RetiredNativeOwner, null)).ToArray();
        var origins = new TimberbornOwnedBurnOrigins(f.Registry);
        origins.Restore(new(retired.Prepend(building), [], []), f.Native);
        var hit = f.Delta(building.EntityId, 1);
        var missing = f.Delta(f.Registrations[0].EntityId, 1);

        foreach (int count in new[] { 1, 64 })
        {
            var deltas = new CellDelta[count];
            deltas[^1] = hit;
            Assert.Equal(building.TargetKey, Assert.Single(origins.Resolve(deltas).Decisions).TargetKey);
            Assert.True(origins.IsRetired(retired[^1].EntityId));
            Assert.False(origins.IsRetired(building.EntityId));
            Assert.Throws<NotSupportedException>(() => origins.Resolve([missing]));
        }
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
