using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void OneArrivalKeepsTheOriginalSaveAndRestoresInCanonicalOrder(int position)
    {
        TimberbornInitialMaterialBody[] bodies = [Tree(A, 3), Tree(B, 4), Building(C, 5)];
        using var f = new Fixture(bodies.Where((_, i) => i != position).ToArray());
        var before = f.Save();
        var bytes = TimberbornWildfirePersistenceCodec.Encode(before);
        var history = before.OwnedMaterial!.History!;
        f.Native.Live.Add(bodies[position].EntityId);
        f.Current = ObserveBodies(bodies.Reverse().ToArray());
        var observed = f.CaptureLifecycle(Grid, history.Owners.Select(o => o.EntityId).ToArray());
        var plan = TimberbornOwnedMembershipPlan.Build(history, before.Consequences, observed);
        var next = plan.History;
        Assert.Equal([A, B, C], next.Owners.Select(o => o.EntityId));
        Assert.Equal([A, B, C], next.NativeDefinitions!.Definitions.Select(d => d.EntityId));
        Assert.Equal([A, B], next.Natural.Select(p => p.EntityId));
        Assert.All(next.Natural, p => Assert.Equal(0, p.AppliedYieldLoss));
        foreach (var owner in history.Owners)
            Assert.Same(owner, next.Owners.Single(o => o.EntityId == owner.EntityId));
        foreach (var original in history.NativeDefinitions!.Definitions)
            Assert.Same(original, next.NativeDefinitions.Get(original.EntityId));
        f.LifecycleStep();
        f.AssertCompleteRestore(f.Save());
        Assert.Equal(bytes, TimberbornWildfirePersistenceCodec.Encode(before));
    }

    [Fact]
    public void NewTreeKeepsRetiredProgressAndExistingInventoryCredit()
    {
        using var f = new Fixture([Tree(A, 3), Warehouse(7)]);
        f.Native.Live.Remove(A);
        f.Current = ObserveBodies([Warehouse(7)]);
        f.LifecycleStep();
        var saved = f.Save();
        var old = saved.OwnedMaterial!.History!;
        var credit = new OwnedStorageCredit(C, "Log", 1, 2);
        var progress = new OwnedNaturalProgress(A, 1, true, true, false, OwnedCharredPresentation.BurnedBody);
        var prior = new TimberbornOwnedConsequenceSnapshot(old.Owners, [progress], [credit], old.NativeDefinitions);
        f.Native.Live.Add(B);
        f.Current = ObserveBodies([Warehouse(7), Tree(B, 4)]);
        var observed = f.CaptureLifecycle(Grid, [A, C]);
        var next = TimberbornOwnedMembershipPlan.Build(prior, saved.Consequences, observed).History;
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, next.Owners[0].Retention);
        Assert.Same(credit, Assert.Single(next.StorageCredits));
        Assert.Same(progress, next.Natural[0]);
        Assert.Equal(B, next.Natural[1].EntityId);
        Assert.Equal(0, next.Natural[1].AppliedYieldLoss);
        Assert.False(next.Natural[1].DeathRequestSatisfied);
    }

    [Fact]
    public void IncrementalHistoryRejectsReusedIdsAndIncompleteOrMismatchedEvidence()
    {
        using var f = new Fixture();
        var history = f.Save().OwnedMaterial!.History!;
        var owner = history.Owners[0];
        var witness = history.NativeDefinitions!.Get(A);
        var empty = new TimberbornOwnedConsequenceSnapshot([], [], [], OwnedNativeDefinitionSet.WithInventoryDeclarations([]));
        var retained = new TimberbornOwnedConsequenceSnapshot(empty, [owner], [witness], []);
        var retired = new OwnedConsequenceOwner(A, owner.Family, OwnedBodyRetention.RetiredNativeOwner, null);
        var afterRetirement = new TimberbornOwnedConsequenceSnapshot([retired], retained.Natural, [], retained.NativeDefinitions);
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(retained, [owner], [witness], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(afterRetirement, [owner], [witness], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(empty, [retired], [witness], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(empty, [owner], [history.NativeDefinitions.Get(B)], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(empty, [owner],
            [OwnedNativeDefinitionWitness.Capture(Tree(A, 3))], []));
        var legacy = new TimberbornOwnedConsequenceSnapshot([], [], [], new OwnedNativeDefinitionSet([]));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(legacy, [owner], [witness], []));
    }
}
