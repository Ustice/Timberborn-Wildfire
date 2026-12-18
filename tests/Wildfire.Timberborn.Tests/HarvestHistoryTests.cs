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
        var damage = plan.Consequences.BurnDamageStates.Select(d => d.TargetKey).Order();
        Assert.Equal(history.Owners.Where(o => o.Retention == OwnedBodyRetention.RetainedBody)
            .Select(o => o.TargetKey.StableId).Order(), damage);
        Assert.NotNull(f.LifecycleStep());
        f.AssertCompleteRestore(f.Save());
        Assert.Equal(bytes, TimberbornWildfirePersistenceCodec.Encode(before));
    }
}
