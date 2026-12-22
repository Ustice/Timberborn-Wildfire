using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DamageReaderFollowsAReplacementInTheSameCell(bool saveBeforeStep)
    {
        using var f = new Fixture();
        var reader = new TimberbornCurrentBurnDamageState(() => f.Session.Damage);
        Assert.True(reader.TryGetStateForCell(3, out var tree));

        f.Native.Live.Remove(A);
        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(B, 4), Building(C, 3)]);
        if (saveBeforeStep) f.SaveNative();
        else Assert.NotNull(f.LifecycleStep());

        Assert.True(reader.TryGetStateForCell(3, out var warehouse));
        Assert.NotEqual(tree.TargetKey, warehouse.TargetKey);
        var expected = new TimberbornBurnDamageTargetKey(
            TimberbornBurnDamageIdentity.ForEntity(C, NativeBurnTargetFamily.Stockpile));
        Assert.True(reader.TryGetState(expected, out var current));
        Assert.Equal(warehouse.TargetKey, current.TargetKey);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void NativeRestoreMatchesSavingTheSameSettlementEditBeforeHandoff(bool remove, bool add)
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        f.Step();
        var saved = f.SaveNative();
        var encoded = TimberbornWildfirePersistenceCodec.Encode(saved);
        if (remove) f.Native.Live.Remove(A);
        if (add) f.Native.Live.Add(C);
        f.Current = ObserveBodies(remove
            ? add ? [Tree(B, 4), Building(C, 3)] : [Tree(B, 4)]
            : [Tree(A, 3), Tree(B, 4), Building(C, 3)]);

        // The persisted payload predates an edit. Compare against the native
        // save path, including spent fuel, historical slots and retired IDs.
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareNativeRestore(
            saved, snapshot => new(snapshot), f.CaptureLifecycle, f.Effects, f.Guard);
        var expected = f.SaveNative();
        var actual = restored.Capture(saved.AshField, saved.BeaverBehavior);
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(expected), TimberbornWildfirePersistenceCodec.Encode(actual));
        Assert.Equal(encoded, TimberbornWildfirePersistenceCodec.Encode(saved));
        Assert.Equal(0, restored.Simulator.Uploads);
        f.AssertCompleteRestore(actual);
        Assert.NotNull(restored.AdvanceNativeWorld(f.CaptureLifecycle));
        Assert.NotNull(f.LifecycleStep());
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(f.SaveNative()),
            TimberbornWildfirePersistenceCodec.Encode(restored.Capture(saved.AshField, saved.BeaverBehavior)));
    }

    [Fact]
    public void NativeRestoreRejectsAnUnobservedLiveOwnerAndRechecksPresenceBeforePublish()
    {
        using var f = new Fixture();
        var saved = f.SaveNative();
        f.Current = ObserveBodies([Tree(B, 4)]);
        Assert.Throws<NotSupportedException>(() => Restore());
        f.Native.Live.Remove(A);
        f.AfterCapture = () => f.Native.Live.Add(A);
        Assert.Throws<ArgumentException>(() => Restore());

        void Restore()
        {
            using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareNativeRestore(
                saved, snapshot => new(snapshot), f.CaptureLifecycle, f.Effects, f.Guard);
        }
    }

    [Fact]
    public void CompleteOwnedRuntimeLoadPreservesOriginalUntilReadyAndCannotFallBackToLegacyCapture()
    {
        using var f = new Fixture();
        var saved = f.Save(); var encoded = TimberbornWildfirePersistenceCodec.Encode(saved);
        var persistence = new TimberbornRuntimePersistence(); persistence.Load(() => encoded);
        Assert.Null(persistence.LoadFailure); Assert.NotNull(persistence.LoadedSnapshot!.OwnedMaterial);
        Assert.Equal(encoded, persistence.EncodeForSave(TimberbornRuntimeInitializationState.Initializing,
            () => throw new Exception("Unpublished capture")));
        persistence.ReleaseRestoredSnapshot();
        Assert.Throws<InvalidOperationException>(() => persistence.EncodeForSave(TimberbornRuntimeInitializationState.Ready,
            () => TimberbornWildfirePersistenceSnapshot.Empty));
        Assert.Equal(encoded, persistence.EncodeForSave(TimberbornRuntimeInitializationState.Initializing,
            () => throw new Exception("Failed replacement changed original")));
        Assert.Equal(encoded, persistence.EncodeForSave(TimberbornRuntimeInitializationState.Ready, () => saved));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeSaveAdmitsBirthOrReplacementBeforeFirstHandoffAndRestoresSpentMaterial(bool replace)
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5)); f.Step();
        var before = f.Session.Simulator.CaptureSnapshot();
        f.Native.Live.Add(C);
        if (replace) f.Native.Live.Remove(A);
        f.Current = ObserveBodies(replace ? [Tree(B, 4), Building(C, 3)] : [Tree(A, 3), Tree(B, 4), Building(C, 3)]);
        var saved = f.SaveNative();
        var material = saved.OwnedMaterial!;
        Assert.Equal(before.Cells, material.CaptureSimulation().Cells);
        Assert.Equal(before.TargetIds, material.CaptureSimulation().TargetIds);
        Assert.Equal(before.Tick, material.CaptureSimulation().Tick);
        Assert.Equal(0, f.Session.Simulator.Uploads);
        Assert.Equal(replace ? OwnedBodyRetention.RetiredNativeOwner : OwnedBodyRetention.RetainedBody,
            material.History!.Owners.Single(owner => owner.EntityId == A).Retention);
        Assert.Contains(material.History.Owners, owner => owner.EntityId == C);
        f.AssertCompleteRestore(saved);
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(saved), TimberbornWildfirePersistenceCodec.Encode(f.SaveNative()));
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(saved,
            snapshot => new(snapshot), (_, _) => f.Current, f.Effects, f.Guard);
        Assert.NotNull(restored.AdvanceNativeWorld(f.CaptureLifecycle));
        var applied = restored.Simulator.CaptureSnapshot();
        Assert.Equal(before.Tick + 1, applied.Tick);
        Assert.Equal(2, PackedCell.Fuel(applied.Cells[3]));
        Assert.Equal(5, PackedCell.Fuel((ushort)Assert.Single(applied.MaterialAuthority.Archives).PackedCell));
        restored.Simulator.RegisterChange(new(3, SetFuel: 1));
        Assert.NotNull(restored.AdvanceNativeWorld(f.CaptureLifecycle));
        Assert.Equal(1, PackedCell.Fuel(restored.Simulator.CaptureSnapshot().Cells[3]));
    }

    [Fact]
    public void NativeSaveRetiresDeletedOwnerWithoutSteppingAndRevealsOriginalMaterialAfterReload()
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5)); f.Step();
        f.Native.Live.Add(C); f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 3)]); f.LifecycleStep();
        var before = f.Session.Simulator.CaptureSnapshot();
        f.Native.Live.Remove(C); f.Current = Observe();
        var saved = f.SaveNative();
        Assert.Equal(before.Cells, saved.OwnedMaterial!.CaptureSimulation().Cells);
        Assert.Equal(before.Tick, saved.OwnedMaterial.CaptureSimulation().Tick);
        f.AssertCompleteRestore(saved);
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(saved,
            snapshot => new(snapshot), (_, _) => f.Current, f.Effects, f.Guard);
        Assert.NotNull(restored.AdvanceNativeWorld(f.CaptureLifecycle));
        Assert.Equal(5, PackedCell.Fuel(restored.Simulator.CaptureSnapshot().Cells[3]));
    }

    [Fact]
    public void NativeSaveRejectsChangingObservationBeforePublicationAndExcludesReentry()
    {
        using var f = new Fixture();
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        var registry = f.Session.Registry; var consumer = f.Session.Consumer; var damage = f.Session.Damage;
        f.Native.Live.Add(C); f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.AfterCapture = () =>
        {
            Assert.Throws<InvalidOperationException>(() => f.SaveNative());
            Assert.Throws<InvalidOperationException>(() => f.LifecycleStep());
            Assert.Throws<InvalidOperationException>(() => f.Session.Dispose());
            f.Current = Observe();
        };
        Assert.ThrowsAny<ArgumentException>(() => f.SaveNative());
        Assert.Same(registry, f.Session.Registry); Assert.Same(consumer, f.Session.Consumer); Assert.Same(damage, f.Session.Damage);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.Equal(0, f.Session.Simulator.Simulations); Assert.Equal(0, f.Session.Simulator.Uploads);
        Assert.Empty(f.Native.TreeCalls); Assert.Empty(f.Native.InventoryCalls); Assert.False(f.Guard.IsIndeterminate);
        f.AfterCapture = null; f.Native.Live.Remove(C);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.SaveNative()));
    }
}
