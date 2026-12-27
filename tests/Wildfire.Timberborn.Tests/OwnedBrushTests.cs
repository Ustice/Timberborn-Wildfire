using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornInitialMaterialBody Thorns(Guid id, int cell, bool legacy = false) =>
        new(id, "Thorns(Clone)", legacy ? TimberbornInitialBodyShape.Unknown : TimberbornInitialBodyShape.Brush,
            [new(default, cell)], [], [], null);

    [Fact]
    public void BrushSpendsOnlyItsOwnFuelAndNeverCreatesHarvestOrStorageReceipts()
    {
        using var f = new Fixture([Thorns(A, 3)]);
        var initial = f.SaveNative();
        var field = initial.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(WildfireMaterialClass.Brush, WildfireMaterialFieldState.Unpack(field.CompanionFields[3]).MaterialClass);
        Assert.Equal(2, PackedCell.Fuel(field.Cells[3]));
        var owner = Assert.Single(initial.OwnedMaterial.History!.Owners);
        Assert.Equal(NativeBurnTargetFamily.Brush, owner.Family);
        Assert.Equal(2, owner.Profile!.Capacity);
        Assert.Empty(owner.Profile.ResourceYields);
        Assert.Empty(owner.Profile.ConstructionResources);

        f.Session.Simulator.RegisterChange(new(3, SetFuel: 1));
        f.LifecycleStep();
        var half = f.SaveNative();
        Assert.Equal(1, Assert.Single(half.Consequences.BurnDamageStates).DamageTaken);
        using var resumed = f.Restore(TimberbornWildfirePersistenceCodec.Decode(TimberbornWildfirePersistenceCodec.Encode(half)));
        Assert.Equal(1, PackedCell.Fuel(resumed.Simulator.CaptureSnapshot().Cells[3]));
        resumed.Simulator.RegisterChange(new(3, SetFuel: 0));
        resumed.AdvanceNativeWorld(f.CaptureLifecycle);
        var spent = resumed.Capture(half.AshField, half.BeaverBehavior);
        Assert.Equal(2, Assert.Single(spent.Consequences.BurnDamageStates).DamageTaken);
        Assert.Empty(spent.OwnedMaterial!.History!.Natural);
        Assert.Empty(spent.OwnedMaterial.History.StorageCredits);
        f.AssertCompleteRestore(spent);
    }

    [Fact]
    public void DamageAloneCannotClearUnspentBrushAfterLoad()
    {
        using var f = new Fixture([Thorns(A, 3)]);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 1));
        f.LifecycleStep();
        var half = f.SaveNative();
        var spent = Assert.Single(half.Consequences.BurnDamageStates) with { DamageTaken = 2 };
        var invalid = half with { Consequences = new([spent]) };
        Assert.Throws<ArgumentException>(() => f.Restore(invalid));
        f.AssertCompleteRestore(half);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BrushUpgradeKeepsTheInertSlotUntilHandoffAndNeverReactivatesRemovedThorns(bool reloadBeforeStep)
    {
        using var f = new Fixture([Thorns(A, 3, true), Thorns(B, 4, true), Tree(C, 5)]);
        f.Session.Simulator.RegisterChange(new(5, SetFuel: 1));
        f.LifecycleStep();
        var saved = f.SaveNative();
        string encoded = TimberbornWildfirePersistenceCodec.Encode(saved);
        var before = saved.OwnedMaterial!.CaptureSimulation();
        f.Native.Live.Remove(B);
        f.Current = ObserveBodies([Thorns(A, 3), Tree(C, 5)]);
        using var restored = RestoreNative(saved);
        var pending = restored.Capture(saved.AshField, saved.BeaverBehavior);
        Assert.Equal(encoded, TimberbornWildfirePersistenceCodec.Encode(saved));
        Assert.Equal(before.Cells, pending.OwnedMaterial!.CaptureSimulation().Cells);
        Assert.Equal(before.SlotIds, pending.OwnedMaterial.CaptureSimulation().SlotIds);
        var owners = pending.OwnedMaterial.History!.Owners;
        Assert.Equal(NativeBurnTargetFamily.Brush, owners[0].Family);
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, owners[1].Retention);
        Assert.Equal(NativeBurnTargetFamily.Passive, owners[1].Family);
        Assert.Equal(saved.Consequences.BurnDamageStates[^1], pending.Consequences.BurnDamageStates[^1]);

        using var again = reloadBeforeStep
            ? RestoreNative(TimberbornWildfirePersistenceCodec.Decode(TimberbornWildfirePersistenceCodec.Encode(pending))) : null;
        var session = again ?? restored;
        Assert.NotNull(session.AdvanceNativeWorld(f.CaptureLifecycle));
        var field = session.Simulator.CaptureSnapshot();
        Assert.Equal(before.TargetIds[3], field.TargetIds[3]);
        Assert.NotEqual(before.SlotIds[3], field.SlotIds[3]);
        Assert.Equal(2, PackedCell.Fuel(field.Cells[3]));
        Assert.Equal(0u, field.TargetIds[4]);
        Assert.Equal(1, PackedCell.Fuel(field.Cells[5]));
        Assert.Equal(2, field.MaterialAuthority.Archives.Length);
        Assert.All(field.MaterialAuthority.Archives, slot => Assert.Equal(0u, slot.PackedCell & 15u));
        session.Simulator.RegisterChange(new(3, SetFuel: 1));
        session.AdvanceNativeWorld(f.CaptureLifecycle);
        var spent = session.Capture(saved.AshField, saved.BeaverBehavior);
        using var last = RestoreNative(spent);
        last.AdvanceNativeWorld(f.CaptureLifecycle);
        Assert.Equal(1, PackedCell.Fuel(last.Simulator.CaptureSnapshot().Cells[3]));
        Assert.Equal(1, last.Capture(saved.AshField, saved.BeaverBehavior).Consequences.BurnDamageStates[0].DamageTaken);

        TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture> RestoreNative(TimberbornWildfirePersistenceSnapshot snapshot) =>
            TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareNativeRestore(
                snapshot, initial => new(initial), f.CaptureLifecycle, f.Effects, f.Guard);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BlockedBrushRemovalWaitsForCommitAndFollowsTheOriginalIdentityAcrossReload(bool clearedByBuilder)
    {
        using var f = new Fixture([Thorns(A, 3), Tree(B, 4)]);
        var attempts = new List<Guid>();
        bool allowed = false;
        var removal = new BrushRemoval(id => { attempts.Add(id); return allowed; });
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 1));
        f.Session.Simulator.RegisterChange(new(4, SetFuel: 0));
        f.LifecycleStep();
        removal.AfterStep(f.Session.Damage);
        Assert.Empty(attempts);

        f.Session.Simulator.RegisterChange(new(3, SetFuel: 0));
        f.LifecycleStep();
        removal.AfterStep(f.Session.Damage);
        Assert.Equal(A, Assert.Single(attempts));
        attempts.Clear();
        var saved = f.SaveNative();
        using var loaded = f.Restore(saved);
        removal = new BrushRemoval(id => { attempts.Add(id); return allowed; });
        removal.Restore(loaded.Damage);
        Assert.Empty(attempts);
        if (clearedByBuilder)
        {
            f.Native.Live.Remove(A);
            f.Native.Live.Add(C);
            f.Current = ObserveBodies([Tree(B, 4), Thorns(C, 3)]);
        }
        allowed = true;
        for (int step = 0; step < 2; step++)
        {
            loaded.AdvanceNativeWorld(f.CaptureLifecycle);
            removal.AfterStep(loaded.Damage);
        }
        if (clearedByBuilder) Assert.Empty(attempts);
        else Assert.Equal(A, Assert.Single(attempts));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BrushUpgradeRefusesOtherInertObjectsAndPriorFuel(bool priorFuel)
    {
        var old = priorFuel ? Thorns(A, 3, true) : new TimberbornInitialMaterialBody(
            A, "Other", TimberbornInitialBodyShape.Unknown, [new(default, 3)], [], [], null);
        using var f = new Fixture([old]);
        var saved = f.SaveNative();
        if (priorFuel)
        {
            var material = saved.OwnedMaterial!;
            var field = material.CaptureSimulation();
            field.Cells[3] = PackedCell.SetFuel(field.Cells[3], 1);
            saved = saved with { OwnedMaterial = new(field, material.Bindings, material.History) };
        }
        f.Current = ObserveBodies([Thorns(A, 3)]);
        Assert.Throws<ArgumentException>(() =>
            TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareNativeRestore(
                saved, _ => throw new InvalidOperationException("Unexpected upload"), f.CaptureLifecycle, f.Effects, f.Guard));
    }

    [Theory]
    [InlineData("Thorns.Folktails")]
    [InlineData("OtherThorns")]
    [InlineData("Thorns(Clone)(Clone)")]
    [InlineData("Pine")]
    public void BrushRequiresAnExactNativeTemplate(string name) =>
        Assert.Throws<NotSupportedException>(() => new TimberbornInitialMaterialBody(
            A, name, TimberbornInitialBodyShape.Brush, [new(default, 3)], [], [], null));
}
