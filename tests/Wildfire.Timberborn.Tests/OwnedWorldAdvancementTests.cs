using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static readonly Guid A = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid B = new("00000000-0000-0000-0000-000000000002");
    private static readonly Guid C = new("00000000-0000-0000-0000-000000000003");
    private static readonly FireGrid Grid = new(3, 1, 2);

    [Fact]
    public void StepMovesRemainingMaterialAndPreservesCanonicalBodyHistory()
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        Assert.Equal(1u, f.Step()!.Value.Step.Tick);
        var before = f.Save();
        f.Current = Observe(move: true);
        Assert.Equal(2u, f.Step()!.Value.Step.Tick);
        var after = f.Save();
        Assert.Equal(before.Consequences.BurnDamageStates, after.Consequences.BurnDamageStates);
        Assert.Equal(5, PackedCell.Fuel(after.OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.Equal(0u, after.OwnedMaterial.CaptureSimulation().TargetIds[3]);
        Assert.Equal(before.OwnedMaterial!.CaptureSimulation().TargetIds[3], after.OwnedMaterial.CaptureSimulation().TargetIds[5]);
        Assert.Equal(1, f.Session.Simulator.Uploads);
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(after,
            snapshot => new(snapshot), (_, _) => f.Current, f.Effects, f.Guard);
        var empty = TimberbornWildfirePersistenceSnapshot.Empty;
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(after),
            TimberbornWildfirePersistenceCodec.Encode(restored.Capture(empty.AshField, empty.BeaverBehavior)));
    }

    [Theory]
    [InlineData("membership")]
    [InlineData("definition")]
    [InlineData("late-movement")]
    public void InvalidNativePreflightLeavesPublishedStateAndGpuUntouched(string mutation)
    {
        using var f = new Fixture();
        var registry = f.Session.Registry; var damage = f.Session.Damage; var consumer = f.Session.Consumer;
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        if (mutation != "late-movement") f.Current = Observe(mutation: mutation);
        else f.AfterCapture = () => f.Current = Observe(move: true);
        Assert.ThrowsAny<ArgumentException>(() => f.Step());
        Assert.Same(registry, f.Session.Registry); Assert.Same(damage, f.Session.Damage); Assert.Same(consumer, f.Session.Consumer);
        Assert.Equal(0, f.Session.Simulator.Simulations); Assert.Equal(0, f.Session.Simulator.Uploads);
        f.AfterCapture = null; f.Current = Observe();
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void UnadmittedMoveDoesNotStepAndCanRetryWithOriginalMaterial()
    {
        using var f = new Fixture(); f.Current = Observe(move: true);
        f.Session.Simulator.MaterialHandoffCapacity = 1;
        Assert.Null(f.Step()); Assert.Equal(0, f.Session.Simulator.Simulations);
        Assert.Equal(0u, f.Session.Simulator.CaptureSnapshot().Tick);
        f.Session.Simulator.MaterialHandoffCapacity = Grid.CellCount;
        Assert.Equal(1u, f.Step()!.Value.Step.Tick);
        Assert.NotEqual(0u, f.Session.Simulator.CaptureSnapshot().TargetIds[5]);
        f.Guard.ThrowIfSaveUnsafe();
    }

    [Fact]
    public void RejectedReceiptPoisonsBeforeConsequenceDelivery()
    {
        using var f = new Fixture(); f.Current = Observe(move: true); f.Session.Simulator.Accepted = false;
        Assert.Throws<InvalidOperationException>(() => f.Step());
        Assert.True(f.Guard.IsIndeterminate); Assert.Empty(f.Native.TreeCalls); Assert.Empty(f.Native.InventoryCalls);
        Assert.Throws<InvalidOperationException>(() => f.Save());
    }

    [Fact]
    public void UploadFailureIsNotAppliedAndReentrantSaveOrStepCannotEscapeTheGuard()
    {
        using var f = new Fixture(); f.Current = Observe(move: true); f.Session.Simulator.FailAt = "Upload";
        f.AfterCapture = () =>
        {
            Assert.Throws<InvalidOperationException>(() => f.Save());
            Assert.Throws<InvalidOperationException>(() => f.Step());
            Assert.Throws<InvalidOperationException>(() => f.Session.Dispose());
        };
        var failure = Assert.Throws<FireSimStepInputException>(() => f.Step());
        Assert.Equal(FireSimStepInputOutcome.NotApplied, failure.Outcome);
        Assert.False(f.Guard.IsIndeterminate); Assert.Equal(0u, f.Session.Simulator.CaptureSnapshot().Tick);
        f.Session.Simulator.FailAt = null;
        Assert.NotNull(f.Step());
    }

    [Fact]
    public void BuildingBirthAndRemovalRevealTheOriginalSpentTreeWithoutRefillingIt()
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        f.Step();
        var original = f.Save();
        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 3)]);
        Assert.Equal(2u, f.LifecycleStep()!.Value.Step.Tick);
        var covered = f.Save();
        Assert.Equal(3, covered.OwnedMaterial!.History!.Owners.Count);
        Assert.Equal(5, PackedCell.Fuel((ushort)Assert.Single(covered.OwnedMaterial.CaptureSimulation().MaterialAuthority.Archives).PackedCell));
        f.Native.Live.Remove(C); f.Current = Observe();
        Assert.Equal(3u, f.LifecycleStep()!.Value.Step.Tick);
        var revealed = f.Save();
        Assert.Equal(5, PackedCell.Fuel(revealed.OwnedMaterial!.CaptureSimulation().Cells[3]));
        Assert.Equal(original.Consequences.BurnDamageStates, revealed.Consequences.BurnDamageStates);
        var retired = revealed.OwnedMaterial.History!.Owners.Single(owner => owner.EntityId == C);
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, retired.Retention); Assert.Null(retired.Profile);
        Assert.Equal(3, revealed.OwnedMaterial.History.NativeDefinitions!.Definitions.Count);
        f.AssertCompleteRestore(revealed);
    }

    [Fact]
    public void ReplacementRetiresOnlyTheAbsentIdentityAndKeepsItsArchiveAndWitness()
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5)); f.Step();
        f.Native.Live.Remove(A); f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(B, 4), Building(C, 3)]);
        Assert.Throws<InvalidOperationException>(() => f.Save()); // Removal must settle before a witnessed save.
        Assert.NotNull(f.LifecycleStep());
        var saved = f.Save();
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, saved.OwnedMaterial!.History!.Owners.Single(owner => owner.EntityId == A).Retention);
        Assert.DoesNotContain(saved.Consequences.BurnDamageStates, state => state.TargetKey == new TimberbornBurnDamageTargetKey(TimberbornBurnDamageIdentity.ForEntity(A, NativeBurnTargetFamily.Tree)).StableId);
        Assert.Equal(5, PackedCell.Fuel((ushort)Assert.Single(saved.OwnedMaterial.CaptureSimulation().MaterialAuthority.Archives).PackedCell));
        f.AssertCompleteRestore(saved);
        f.Native.Live.Add(A); f.Current = ObserveBodies([Tree(A, 5), Tree(B, 4), Building(C, 3)]);
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        Assert.False(f.Guard.IsIndeterminate);
    }

    [Theory]
    [InlineData(TimberbornOwnedBodyPresence.Deleted)]
    [InlineData(TimberbornOwnedBodyPresence.Uninitialized)]
    [InlineData(TimberbornOwnedBodyPresence.InvalidNativeReference)]
    public void PartialNativeRemovalCannotRetireBodyAccounting(TimberbornOwnedBodyPresence presence)
    {
        using var f = new Fixture();
        var registry = f.Session.Registry;
        Assert.Throws<NotSupportedException>(() => f.Session.AdvanceNativeWorld((_, ids) => new(f.Current,
            ids.Select(id => new KeyValuePair<Guid, TimberbornOwnedBodyPresence>(id, id == A ? presence : TimberbornOwnedBodyPresence.Live)))));
        Assert.Same(registry, f.Session.Registry); Assert.Equal(2, f.Session.Damage.States.Count);
        Assert.Equal(0, f.Session.Simulator.Simulations); Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void NewUnreadyMaterialRejectsWithoutPublishingFreshAccounting()
    {
        using var f = new Fixture(); f.Native.Live.Add(C);
        var registry = f.Session.Registry;
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Tree(C, 5, enabled: false)]);
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        Assert.Same(registry, f.Session.Registry); Assert.Equal(2, f.Session.Damage.States.Count);
        Assert.Equal(0, f.Session.Simulator.Simulations); Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void NewPendingConstructionCanWaitAndRestoreUntilTheFinishedBodyIsAdmittedOnce()
    {
        using var f = new Fixture(); f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4)], excluded:
            [new(C, "SmallWarehouse.IronTeeth", TimberbornInitialCaptureExclusion.PendingConstruction)]);
        Assert.NotNull(f.LifecycleStep());
        var waiting = f.Save();
        Assert.Equal(2, waiting.OwnedMaterial!.History!.Owners.Count);
        Assert.Equal(0u, waiting.OwnedMaterial.CaptureSimulation().TargetIds[5]);
        f.AssertCompleteRestore(waiting);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        Assert.NotNull(f.LifecycleStep());
        var built = f.Save();
        Assert.Equal(3, built.OwnedMaterial!.History!.Owners.Count);
        Assert.Equal(2, PackedCell.Fuel(built.OwnedMaterial.CaptureSimulation().Cells[5]));
        f.AssertCompleteRestore(built);
        f.Session.Simulator.RegisterChange(new(5, SetFuel: 1)); Assert.NotNull(f.LifecycleStep());
        Assert.NotNull(f.LifecycleStep());
        Assert.Equal(1, PackedCell.Fuel(f.Save().OwnedMaterial!.CaptureSimulation().Cells[5]));
    }

    [Fact]
    public void CancelingAnUnadmittedConstructionSiteDoesNotInventMaterialHistory()
    {
        using var f = new Fixture(); f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4)], excluded:
            [new(C, "SmallWarehouse.IronTeeth", TimberbornInitialCaptureExclusion.PendingConstruction)]);
        Assert.NotNull(f.LifecycleStep()); f.Native.Live.Remove(C); f.Current = Observe();
        Assert.NotNull(f.LifecycleStep());
        var saved = f.Save();
        Assert.Equal(2, saved.OwnedMaterial!.History!.Owners.Count);
        Assert.Empty(saved.OwnedMaterial.CaptureSimulation().MaterialAuthority.Archives);
        f.AssertCompleteRestore(saved);
    }

    [Theory]
    [InlineData(TimberbornInitialCaptureExclusion.EmptyTreeRemnant, true)]
    [InlineData(TimberbornInitialCaptureExclusion.TreeLeftover, false)]
    public void UnownedTreeRemnantRequiresExplicitEmptyEvidence(TimberbornInitialCaptureExclusion reason, bool supported)
    {
        using var f = new Fixture(); f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4)], excluded: [new(C, "Pine", reason)]);
        if (!supported)
        {
            Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
            Assert.Equal(0, f.Session.Simulator.Uploads);
            return;
        }
        Assert.NotNull(f.LifecycleStep());
        var saved = f.SaveCurrent();
        Assert.Equal(2, saved.OwnedMaterial!.History!.Owners.Count);
        Assert.Equal(0u, saved.OwnedMaterial.CaptureSimulation().TargetIds[5]);
        Assert.Empty(saved.OwnedMaterial.CaptureSimulation().MaterialAuthority.Archives);
        f.AssertCompleteRestore(saved);
        f.Native.Live.Remove(C); f.Current = Observe();
        Assert.NotNull(f.LifecycleStep());
        Assert.Equal(2, f.Save().OwnedMaterial!.History!.Owners.Count);
    }

    [Fact]
    public void EmptyRemnantEvidenceChangingDuringPreflightCannotPublish()
    {
        using var f = new Fixture(); f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4)], excluded:
            [new(C, "Pine", TimberbornInitialCaptureExclusion.EmptyTreeRemnant)]);
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        f.AfterCapture = () => f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4)], excluded:
            [new(C, "Pine", TimberbornInitialCaptureExclusion.TreeLeftover)]);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.Equal(0, f.Session.Simulator.Uploads);
        Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void AnExistingBodyEnteringConstructionCannotBeDroppedOrReadmittedAsNew()
    {
        using var f = new Fixture(); f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]); Assert.NotNull(f.LifecycleStep());
        var before = f.Save(); var registry = f.Session.Registry;
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4)], excluded:
            [new(C, "SmallWarehouse.IronTeeth", TimberbornInitialCaptureExclusion.PendingConstruction)]);
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep()); Assert.Same(registry, f.Session.Registry);
        Assert.Equal(before.Consequences.BurnDamageStates, f.Save().Consequences.BurnDamageStates);
        Assert.Equal(before.OwnedMaterial!.CaptureSimulation().Tick, f.Session.Simulator.CaptureSnapshot().Tick);
        Assert.False(f.Guard.IsIndeterminate);
    }

    [Theory]
    [InlineData(TimberbornInitialBodyShape.Tree, "Pine", "Log", TimberbornCapturedYieldRole.Cuttable)]
    [InlineData(TimberbornInitialBodyShape.Crop, "Carrot", "Carrot", TimberbornCapturedYieldRole.Cuttable)]
    [InlineData(TimberbornInitialBodyShape.Crop, "Canola", "CanolaSeeds", TimberbornCapturedYieldRole.Cuttable)]
    [InlineData(TimberbornInitialBodyShape.Vegetation, "BlueberryBush", "Berries", TimberbornCapturedYieldRole.Gatherable)]
    public void VerifiedInitialGrowthAdmitsBodyOnceAndMaturityKeepsSpentFuel(TimberbornInitialBodyShape shape,
        string spec, string good, TimberbornCapturedYieldRole role)
    {
        using var f = new Fixture(); f.Native.Live.Add(C);
        TimberbornInitialMaterialBody Plant(bool mature) => new(C, spec, shape, [new(new(0, 0, 0), 5)],
            [new(role, role.ToString(), good, mature ? 2 : 0, good, 2, false, mature)], [], null);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Plant(false)], new Dictionary<Guid, float> { [C] = 0.1f });
        Assert.NotNull(f.LifecycleStep());
        var first = f.Save();
        int initialFuel = TimberbornBurnableCatalog.Default.Lookup(spec).FuelValue;
        Assert.Equal(initialFuel, PackedCell.Fuel(first.OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.NotEqual(0u, first.OwnedMaterial.CaptureSimulation().TargetIds[5]);
        var profile = first.OwnedMaterial.History!.Owners.Single(owner => owner.EntityId == C).Profile!;
        Assert.True(profile.Capacity > 0);
        Assert.Equal(0, f.Current.RetainedBodies.Single(body => body.EntityId == C).Yields[0].ActualAmount);
        f.AssertCompleteRestore(first);
        int spent = Math.Min(1, initialFuel);
        f.Session.Simulator.RegisterChange(new(5, SetFuel: (byte)spent)); Assert.NotNull(f.LifecycleStep());
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Plant(true)], new Dictionary<Guid, float> { [C] = 1f });
        Assert.NotNull(f.LifecycleStep());
        var mature = f.Save();
        Assert.Equal(spent, PackedCell.Fuel(mature.OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.True(profile.Matches(mature.OwnedMaterial.History!.Owners.Single(owner => owner.EntityId == C).Profile!));
        f.AssertCompleteRestore(mature);
    }

    [Fact]
    public void ChangedInitialGrowthDuringPreflightCannotPublishAPlantOrAdvanceGpu()
    {
        using var f = new Fixture(); f.Native.Live.Add(C);
        TimberbornOwnedRestoreObservation Growing(float progress) => ObserveBodies(
            [Tree(A, 3), Tree(B, 4), Tree(C, 5, enabled: false)], new Dictionary<Guid, float> { [C] = progress });
        f.Current = Growing(0.1f); f.AfterCapture = () => f.Current = Growing(0.2f);
        var registry = f.Session.Registry;
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Same(registry, f.Session.Registry); Assert.Equal(2, f.Session.Damage.States.Count);
        Assert.Equal(0u, f.Session.Simulator.CaptureSnapshot().Tick); Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void DemolitionRecoveryGetsOnlyPhysicalStockMaterialAndRetiresWithoutLosingOriginalHistory()
    {
        using var f = new Fixture();
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.Native.Live.Add(C);
        Assert.NotNull(f.LifecycleStep());
        var pile = Guid.Parse("00000000-0000-0000-0000-000000000004");
        var stock = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.RecoveredGoodStack, "GoodStack");
        var recovered = new TimberbornInitialMaterialBody(pile, "RecoveredGoodStack", TimberbornInitialBodyShape.RecoveredGoodStack,
            [new(new(0, 0, 0), 5)], [], [new(stock, true, [new("Log", 3)])], null);
        f.Native.Live.Remove(C); f.Native.Live.Add(pile);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), recovered]);
        Assert.NotNull(f.LifecycleStep());
        var saved = f.Save();
        var history = saved.OwnedMaterial!.History!;
        var owner = Assert.Single(history.Owners, value => value.EntityId == pile);
        Assert.Equal(NativeBurnTargetFamily.RecoveredStock, owner.Family);
        Assert.Equal(0, owner.Profile!.Capacity);
        Assert.Empty(owner.Profile.AccountedResources);
        Assert.Equal(TimberbornResourceFuelCatalog.Default.Lookup("Log").FuelValue,
            PackedCell.Fuel(saved.OwnedMaterial.CaptureSimulation().Cells[5]));
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, Assert.Single(history.Owners, value => value.EntityId == C).Retention);
        f.AssertCompleteRestore(saved);
        f.Native.Live.Remove(pile); f.Current = Observe();
        Assert.NotNull(f.LifecycleStep());
        var empty = f.Save();
        Assert.Equal(0, PackedCell.Fuel(empty.OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.Equal(2, empty.OwnedMaterial.History!.Owners.Count(owner => owner.Retention == OwnedBodyRetention.RetiredNativeOwner));
        f.AssertCompleteRestore(empty);
    }

    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(false, 1, false)]
    [InlineData(true, 0, true)]
    [InlineData(true, 1, false)]
    public void StandingDeadPlantRetainsOnlySavedMaterialThroughAdvanceAndRestore(bool bush, byte fuel, bool enabledOnDeath)
    {
        using var f = new Fixture();
        var role = bush ? TimberbornCapturedYieldRole.Gatherable : TimberbornCapturedYieldRole.Cuttable;
        var good = bush ? "Berries" : "CanolaSeeds";
        TimberbornInitialMaterialBody Plant(bool enabled) => new(C, bush ? "BlueberryBush" : "Canola",
            bush ? TimberbornInitialBodyShape.Vegetation : TimberbornInitialBodyShape.Crop,
            [new(new(0, 0, 0), 5)], [new(role, role.ToString(), good, enabled ? 3 : 0, good, 3, !bush, enabled)], [], null);
        f.Native.Live.Add(C); f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Plant(true)]); f.LifecycleStep();
        f.Session.Simulator.RegisterChange(new(5, SetFuel: fuel)); f.LifecycleStep();
        var before = f.Save();
        var current = ObserveBodies([Tree(A, 3), Tree(B, 4), Plant(enabledOnDeath)]);
        f.Current = new(current.CurrentWorld, current.RetainedBodies, current.States.Select(state =>
            state.EntityId == C ? new TimberbornRetainedBodyObservation(C, null, true, false, [], supportsRetainedFieldPlantMaterial: true) : state));
        Assert.DoesNotContain(C, f.Current.CaptureFreshEligibleOwners([A, B, C]));
        var registry = f.Session.Registry;
        Assert.NotNull(f.LifecycleStep());
        Assert.Same(registry, f.Session.Registry);
        var after = f.SaveCurrent();
        Assert.Equal(fuel, PackedCell.Fuel(after.OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.Equal(before.Consequences.BurnDamageStates, after.Consequences.BurnDamageStates);
        f.AssertCompleteRestore(after);
        f.Native.Live.Remove(C); f.Current = Observe(); f.LifecycleStep();
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, f.SaveCurrent().OwnedMaterial!.History!.Owners.Single(owner => owner.EntityId == C).Retention);
    }

    [Fact]
    public void FullyBurnedTreeRemnantPreservesSpentMaterialThroughSaveRestoreAndRetirement()
    {
        using var f = new Fixture([ThreeCellTree()]);
        f.Native.TreeYieldReceipt = 2;
        for (int cell = 3; cell <= 5; cell++) f.Session.Simulator.RegisterChange(new(cell, SetFuel: 0));
        Assert.NotNull(f.LifecycleStep());
        var burned = f.Save();
        Assert.Equal(24, Assert.Single(burned.Consequences.BurnDamageStates).DamageTaken);
        Assert.True(Assert.Single(burned.OwnedMaterial!.History!.Natural).LeftoverRequestSatisfied);
        f.Current = ObserveTreeRemnant();
        Assert.Empty(f.Current.CaptureFreshEligibleOwners([A]));
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(burned), TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent()));
        f.AssertCompleteRestore(burned);
        int nativeCalls = f.Native.TreeCalls.Count;
        Assert.NotNull(f.LifecycleStep());
        var after = f.SaveCurrent();
        Assert.Equal(nativeCalls, f.Native.TreeCalls.Count);
        Assert.All(after.OwnedMaterial!.CaptureSimulation().Cells.Skip(3), cell => Assert.Equal(0, PackedCell.Fuel(cell)));
        f.Native.Live.Remove(A); f.Current = ObserveBodies([]);
        Assert.NotNull(f.LifecycleStep());
        var retired = f.SaveCurrent();
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, Assert.Single(retired.OwnedMaterial!.History!.Owners).Retention);
        Assert.Empty(retired.Consequences.BurnDamageStates);
        f.AssertCompleteRestore(retired);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HarvestedTreeRemnantCannotEraseUnspentOwnedMaterial(bool partialBurn)
    {
        using var f = new Fixture([ThreeCellTree()]);
        if (partialBurn)
        {
            f.Session.Simulator.RegisterChange(new(3, SetFuel: 0));
            f.LifecycleStep();
        }
        var before = f.Save();
        f.Current = ObserveTreeRemnant();
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        Assert.Throws<NotSupportedException>(() => f.SaveCurrent());
        Assert.Throws<NotSupportedException>(() => f.AssertCompleteRestore(before));
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(before), TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void RemnantNativeStateChangingDuringCaptureRejectsWithoutPublishing()
    {
        using var f = new Fixture([ThreeCellTree()]);
        for (int cell = 3; cell <= 5; cell++) f.Session.Simulator.RegisterChange(new(cell, SetFuel: 0));
        f.LifecycleStep();
        f.Current = ObserveTreeRemnant();
        var before = f.Save();
        f.AfterCapture = () => f.Current = ObserveBodies([ThreeCellTree()]);
        Assert.ThrowsAny<ArgumentException>(() => f.SaveCurrent());
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(before), TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.False(f.Guard.IsIndeterminate);
    }

    private static TimberbornInitialMaterialBody ThreeCellTree() => new(A, "Pine", TimberbornInitialBodyShape.Tree,
        [new(new(0, 0, 0), 3), new(new(0, 0, 1), 4), new(new(0, 0, 2), 5)],
        [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", 2, "Log", 2, false, true)], [], null);

    [Theory]
    [InlineData("death")]
    [InlineData("leftover")]
    [InlineData("presentation")]
    public void FullBodyDamageAloneCannotAuthorizeAnUnreceiptedNativeRemnant(string missing)
    {
        using var f = new Fixture([ThreeCellTree()]);
        for (int cell = 3; cell <= 5; cell++) f.Session.Simulator.RegisterChange(new(cell, SetFuel: 0));
        f.LifecycleStep();
        var saved = f.Save(); var history = saved.OwnedMaterial!.History!;
        var progress = Assert.Single(history.Natural);
        var incomplete = new TimberbornOwnedConsequenceSnapshot(history.Owners,
            [new(A, progress.AppliedYieldLoss, progress.DryRequestSatisfied, missing != "death",
                missing != "leftover", missing == "presentation" ? OwnedCharredPresentation.None : OwnedCharredPresentation.BurnedLeftover)],
            history.StorageCredits, history.NativeDefinitions);
        Assert.Throws<NotSupportedException>(() => TimberbornOwnedRemnantValidation.RequireSupported(
            ObserveTreeRemnant(), incomplete, saved.Consequences));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void VerifiedEmptyHarvestDetachesTreeMaterialWithoutErasingItsHistory(bool partialBurn)
    {
        using var f = new Fixture([ThreeCellTree()]);
        if (partialBurn) { f.Session.Simulator.RegisterChange(new(3, SetFuel: 5)); f.LifecycleStep(); }
        var before = f.Save();
        f.Current = ObserveTreeRemnant(emptyHarvest: true);
        Assert.NotNull(f.LifecycleStep());
        var saved = f.SaveCurrent(); var simulation = saved.OwnedMaterial!.CaptureSimulation();
        Assert.All(simulation.TargetIds, target => Assert.Equal(0u, target));
        Assert.Equal(3, simulation.MaterialAuthority.Archives.Length);
        Assert.Equal(partialBurn ? 21 : 24, simulation.MaterialAuthority.Archives.Sum(value => PackedCell.Fuel((ushort)value.PackedCell)));
        Assert.Equal(before.Consequences.BurnDamageStates, saved.Consequences.BurnDamageStates);
        Assert.True(Assert.Single(before.OwnedMaterial!.History!.Owners).Profile!.Matches(Assert.Single(saved.OwnedMaterial.History!.Owners).Profile!));
        Assert.False(Assert.Single(saved.OwnedMaterial.History.Natural).LeftoverRequestSatisfied);
        Assert.Empty(f.Native.TreeCalls); // Native harvest itself never becomes a fire consequence.
        f.AssertCompleteRestore(saved);
        Assert.NotNull(f.LifecycleStep());
        Assert.Equal(simulation.MaterialAuthority.Archives, f.SaveCurrent().OwnedMaterial!.CaptureSimulation().MaterialAuthority.Archives);
        f.Native.Live.Remove(A); f.Current = ObserveBodies([]); f.LifecycleStep();
        var retired = f.SaveCurrent();
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, Assert.Single(retired.OwnedMaterial!.History!.Owners).Retention);
        Assert.Equal(simulation.MaterialAuthority.Archives, retired.OwnedMaterial.CaptureSimulation().MaterialAuthority.Archives);
        f.AssertCompleteRestore(retired);
    }

    private static TimberbornOwnedRestoreObservation ObserveTreeRemnant(bool emptyHarvest = false)
    {
        var body = ThreeCellTree();
        var remnant = new TimberbornInitialMaterialBody(A, body.SpecId, body.Shape, body.Footprint,
            [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", 0, "Log", 2, false, false)], [], null);
        var observed = ObserveBodies([remnant]);
        return new(observed.CurrentWorld, observed.RetainedBodies,
            [new(A, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, [], supportsEmptyTreeRemnant: emptyHarvest)]);
    }

    [Fact]
    public void CurrentWorldCapturePreservesExactStateWithoutAdvancingOrPublishing()
    {
        using var f = new Fixture();
        var before = f.Save(); var registry = f.Session.Registry; var consumer = f.Session.Consumer;
        var captured = f.SaveCurrent();
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(before), TimberbornWildfirePersistenceCodec.Encode(captured));
        Assert.Same(registry, f.Session.Registry); Assert.Same(consumer, f.Session.Consumer);
        Assert.Equal(0, f.Session.Simulator.Uploads); Assert.Empty(f.Native.TreeCalls); Assert.Empty(f.Native.InventoryCalls);
        f.AssertCompleteRestore(captured);
    }

    [Theory]
    [InlineData("membership")]
    [InlineData("definition")]
    [InlineData("pending-retained")]
    [InlineData("late-movement")]
    public void CurrentWorldCaptureRejectsUnrestorableNativeStateWithoutPublication(string mutation)
    {
        using var f = new Fixture();
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        var registry = f.Session.Registry; var consumer = f.Session.Consumer;
        f.Current = mutation == "pending-retained" ? ObserveBodies([Tree(B, 4)], excluded:
            [new(A, "Pine", TimberbornInitialCaptureExclusion.PendingConstruction)]) :
            Observe(mutation: mutation == "late-movement" ? null : mutation);
        if (mutation == "late-movement") f.AfterCapture = () => f.Current = Observe(move: true);
        Assert.ThrowsAny<ArgumentException>(() => f.SaveCurrent());
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.Same(registry, f.Session.Registry); Assert.Same(consumer, f.Session.Consumer);
        Assert.Equal(0, f.Session.Simulator.Uploads); Assert.Empty(f.Native.TreeCalls); Assert.Empty(f.Native.InventoryCalls);
        f.Current = Observe(); f.AfterCapture = null;
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent()));
    }

    [Fact]
    public void CurrentWorldCaptureExcludesReentrantOperationsAndAllowsRetry()
    {
        using var f = new Fixture();
        f.AfterCapture = () =>
        {
            Assert.Throws<InvalidOperationException>(() => f.Save());
            Assert.Throws<InvalidOperationException>(() => f.SaveCurrent());
            Assert.Throws<InvalidOperationException>(() => f.Step());
            Assert.Throws<InvalidOperationException>(() => f.Session.Dispose());
        };
        Assert.NotNull(f.SaveCurrent());
        f.AfterCapture = null;
        Assert.NotNull(f.Step()); Assert.NotNull(f.SaveCurrent());
    }

    private static TimberbornOwnedRestoreObservation Observe(bool move = false, string? mutation = null)
    {
        TimberbornInitialMaterialBody Body(Guid id, int cell) => new(id, "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), cell)], [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", 2, "Log", mutation == "definition" ? 3 : 2, false, true)], [], null);
        var bodies = mutation == "membership" ? new[] { Body(A, 3) } : new[] { Body(A, move ? 5 : 3), Body(B, 4) };
        return ObserveBodies(bodies);
    }

    private static TimberbornInitialMaterialBody Tree(Guid id, int cell, bool enabled = true) => new(id, "Pine", TimberbornInitialBodyShape.Tree,
        [new(new(0, 0, 0), cell)], [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", enabled ? 2 : 0, "Log", 2, false, enabled)], [], null);
    private static TimberbornInitialMaterialBody Building(Guid id, int cell) => new(id, "SmallWarehouse.IronTeeth", TimberbornInitialBodyShape.Stockpile,
        [new(new(0, 0, 0), cell)], [], [], [new("Log", 3)]);

    private static TimberbornOwnedRestoreObservation ObserveBodies(TimberbornInitialMaterialBody[] bodies, IReadOnlyDictionary<Guid, float>? growth = null, TimberbornInitialExcludedEntity[]? excluded = null)
    {
        var world = new TimberbornInitialWorldCapture(Grid, bodies, excluded ?? [], [],
            TimberbornInitialEnvironmentCapture.ForOwnedDomain(new(Grid, new(3, 1, 1)), [0, 1, 2],
                [new(3, 0, 0, false, false), new(4, 0, 0, false, false), new(5, 0, 0, false, false)], []),
            new(bodies.Select(body => new TimberbornBodyInventoryDeclarations(body.EntityId, body.Inventories.Select(inventory => inventory.Declaration)))));
        return new(world, bodies, bodies.Select(body => new TimberbornRetainedBodyObservation(body.EntityId, null, false, true, body.Inventories.Select(inventory => inventory.Declaration),
            growth is not null && growth.TryGetValue(body.EntityId, out var progress) ? progress : null)));
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativeResourceTransaction Guard = new();
        internal readonly OwnedConsequenceBatchTests.NativeFake Native = new();
        internal TimberbornOwnedRestoreObservation Current;
        internal Action? AfterCapture;
        internal TimberbornOwnedNativeEffects Effects => new(Native, Native, Native, Native, Native);
        internal readonly TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture> Session;
        internal Fixture(TimberbornInitialMaterialBody[]? bodies = null)
            : this(bodies is null ? Observe() : ObserveBodies(bodies)) { }

        internal Fixture(TimberbornOwnedRestoreObservation current)
        {
            Current = current;
            Native.Live.Clear(); Native.Live.UnionWith(Current.RetainedBodies.Select(body => body.EntityId));
            Session = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareInitial(current.CurrentWorld.Grid,
                _ => Current.CurrentWorld, capture => TimberbornNativeInitialAccounting.Compose(capture, FireSimParameters.Default, 0),
                snapshot => new(snapshot), Effects, Guard);
        }
        internal TimberbornOwnedStepDelivery? Step() => Session.AdvanceRetainedWorld((_, _) =>
        { var observed = Current; AfterCapture?.Invoke(); return observed; });
        internal TimberbornOwnedStepDelivery? LifecycleStep() => Session.AdvanceNativeWorld(CaptureLifecycle);

        internal TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture> Restore(TimberbornWildfirePersistenceSnapshot saved) =>
            TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(saved,
                snapshot => new(snapshot), (_, _) => Current, Effects, Guard);

        internal void AssertCompleteRestore(TimberbornWildfirePersistenceSnapshot saved)
        {
            using var restored = Restore(saved);
            var empty = TimberbornWildfirePersistenceSnapshot.Empty;
            Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(saved),
                TimberbornWildfirePersistenceCodec.Encode(restored.Capture(empty.AshField, empty.BeaverBehavior)));
        }
        internal TimberbornWildfirePersistenceSnapshot SaveCurrent()
        {
            var empty = TimberbornWildfirePersistenceSnapshot.Empty;
            return Session.CaptureCurrentWorld(empty.AshField, empty.BeaverBehavior, (_, _) =>
            { var observed = Current; AfterCapture?.Invoke(); return observed; });
        }
        internal TimberbornOwnedLifecycleObservation CaptureLifecycle(FireGrid grid, IReadOnlyList<Guid> ids)
        {
            Assert.Equal(Current.CurrentWorld.Grid, grid);
            var observed = new TimberbornOwnedLifecycleObservation(Current,
                ids.Select(id => new KeyValuePair<Guid, TimberbornOwnedBodyPresence>(id, Native.ObservePresence(id))));
            AfterCapture?.Invoke();
            return observed;
        }
        internal TimberbornWildfirePersistenceSnapshot SaveNative()
        {
            var empty = TimberbornWildfirePersistenceSnapshot.Empty;
            return Session.CaptureCurrentNativeWorld(empty.AshField, empty.BeaverBehavior, CaptureLifecycle);
        }
        internal TimberbornWildfirePersistenceSnapshot Save()
        {
            var empty = TimberbornWildfirePersistenceSnapshot.Empty;
            return Session.Capture(empty.AshField, empty.BeaverBehavior);
        }
        public void Dispose() => Session.Dispose();
    }
}
