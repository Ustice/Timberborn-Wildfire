using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornInitialMaterialBody Carrot(Guid id, int cell) =>
        new(id, "Carrot", TimberbornInitialBodyShape.Crop, [new(new(0, 0, 0), cell)],
            [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Carrot", 2, "Carrot", 2, false, true)], [], null);

    [Fact]
    public void TwoHarvestsAndReplantingAtTheSameCellsKeepDistinctHistories()
    {
        var last = Guid.Parse("00000000-0000-0000-0000-000000000004");
        var store = Guid.Parse("00000000-0000-0000-0000-000000000005");
        using var f = new Fixture([Carrot(B, 3), Carrot(last, 4), Building(store, 5)]);
        var before = f.Save();
        var bytes = TimberbornWildfirePersistenceCodec.Encode(before);
        var old = before.OwnedMaterial!.History!;
        f.Native.Live.ExceptWith([B, last]);
        f.Native.Live.UnionWith([A, C]);
        f.Current = ObserveBodies([Building(store, 5), Carrot(C, 4), Carrot(A, 3)]);
        var observed = f.CaptureLifecycle(Grid, [B, last, store]);
        var plan = TimberbornOwnedMembershipPlan.Build(old, before.Consequences, observed);
        var history = plan.History;
        Assert.Equal([A, B, C, last, store], history.Owners.Select(o => o.EntityId));
        Assert.Equal([A, B, C, last, store], history.NativeDefinitions!.Definitions.Select(d => d.EntityId));
        Assert.Equal([A, B, C, last], history.Natural.Select(n => n.EntityId));
        Assert.Same(old.Owners[2], history.Owners[4]);
        Assert.Same(old.Natural[0], history.Natural[1]);
        Assert.Same(old.Natural[1], history.Natural[3]);
        Assert.Equal([B, last], history.Owners.Where(o => o.Retention == OwnedBodyRetention.RetiredNativeOwner)
            .Select(o => o.EntityId));
        var damage = plan.Consequences.BurnDamageStates.Select(d => d.TargetKey);
        Assert.Equal(history.Owners.Where(o => o.Retention == OwnedBodyRetention.RetainedBody)
            .Select(o => o.TargetKey.StableId), damage);
        Assert.NotNull(f.LifecycleStep());
        f.AssertCompleteRestore(f.Save());
        Assert.Equal(bytes, TimberbornWildfirePersistenceCodec.Encode(before));
    }

    [Fact]
    public void ASecondHarvestUsesLiveDamagePositionsAfterTheFirstOwnerRetires()
    {
        using var f = new Fixture([Carrot(A, 3), Carrot(B, 4), Carrot(C, 5)]);
        f.Native.Live.Remove(A);
        f.Current = ObserveBodies([Carrot(B, 4), Carrot(C, 5)]);
        Assert.NotNull(f.LifecycleStep());
        var before = f.Save();
        var prior = before.OwnedMaterial!.History!;
        f.Native.Live.Remove(B);
        f.Current = ObserveBodies([Carrot(C, 5)]);
        var observation = f.CaptureLifecycle(Grid, [A, B, C]);
        var removed = Assert.Single(observation.FindMembershipChanges(prior).Retirements);
        Assert.Equal(1, removed.OwnerIndex);
        Assert.Equal(0, removed.DamageIndex);
        Assert.Equal(prior.Owners[1].TargetKey.StableId, removed.TargetKey);
        var plan = TimberbornOwnedMembershipPlan.Build(prior, before.Consequences, observation);
        Assert.Equal(prior.Owners[2].TargetKey.StableId, Assert.Single(plan.Consequences.BurnDamageStates).TargetKey);
        Assert.NotNull(f.LifecycleStep());
        f.AssertCompleteRestore(f.Save());
    }

    [Fact]
    public void RetirementAlonePreservesEvidenceAndRejectsStaleOrRepeatedPositions()
    {
        using var f = new Fixture();
        var history = f.Save().OwnedMaterial!.History!;
        var retired = new TimberbornOwnedConsequenceSnapshot(history, [], [], [0, 1]);
        Assert.Same(history.NativeDefinitions, retired.NativeDefinitions);
        Assert.Same(history.Natural, retired.Natural);
        Assert.All(history.Owners, o => Assert.Equal(OwnedBodyRetention.RetainedBody, o.Retention));
        Assert.All(retired.Owners, o => Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, o.Retention));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(retired, [], [], [0]));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(history, [], [], [0, 0]));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(history, [], [], [1, 0]));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(history, [], [], [2]));
    }

    [Fact]
    public void BatchAdmissionRejectsUnorderedOrDuplicateOwnersAndMissingProof()
    {
        using var f = new Fixture();
        var history = f.Save().OwnedMaterial!.History!;
        var empty = new TimberbornOwnedConsequenceSnapshot([], [], [], OwnedNativeDefinitionSet.WithInventoryDeclarations([]));
        var a = history.Owners[0];
        var b = history.Owners[1];
        var wa = history.NativeDefinitions!.Get(A);
        var wb = history.NativeDefinitions.Get(B);
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(empty, [b, a], [wb, wa], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(empty, [a, a], [wa, wa], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(empty, [a, b], [wa], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(empty, [a, b], [wa, wa], []));
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedConsequenceSnapshot(empty, [a, b], [wa, wb], [0]));
    }
}
