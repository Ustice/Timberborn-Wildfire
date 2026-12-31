using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Fact]
    public void NativeRestoreAdmitsWoodFromATreeCutDuringAnOutageWithoutOtherSettlementChanges()
    {
        using var f = new Fixture([HarvestTree(false, 0)]);
        var saved = f.SaveNative();
        f.Native.InventoryAvailable.Add(A);
        f.Native.Amounts[A] = 4;
        f.Current = HarvestObservation(4);

        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareNativeRestore(
            saved, snapshot => new(snapshot), f.CaptureLifecycle, f.Effects, f.Guard);
        var expected = f.SaveNative();
        var actual = restored.Capture(saved.AshField, saved.BeaverBehavior);
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(expected), TimberbornWildfirePersistenceCodec.Encode(actual));
        Assert.Equal(0, restored.Simulator.Uploads);
        f.AssertCompleteRestore(actual);
        Assert.NotNull(restored.AdvanceNativeWorld(f.CaptureLifecycle));
        var simulation = restored.Simulator.CaptureSnapshot();
        Assert.Equal(3, simulation.MaterialAuthority.Archives.Length);
        Assert.Equal(2, PackedCell.Fuel(simulation.Cells[3]));
        Assert.Equal(0u, simulation.TargetIds[4]);
        Assert.Equal(0u, simulation.TargetIds[5]);
        Assert.Empty(f.Native.InventoryCalls);
    }

    [Fact]
    public void NativeRestoreRequiresStableHarvestEvidenceAndCannotResurrectTheTree()
    {
        using var f = new Fixture([HarvestTree(false, 0)]);
        var standing = f.Current;
        var saved = f.SaveNative();
        f.Current = HarvestObservation(4);
        Assert.Throws<ArgumentException>(() => f.AssertCompleteRestore(saved));

        f.AfterCapture = () => f.Current = HarvestObservation(3);
        Assert.Throws<ArgumentException>(() => Restore(saved));
        f.AfterCapture = null;
        var harvested = f.SaveNative();
        f.Current = standing;
        Assert.Throws<NotSupportedException>(() => Restore(harvested));
        Assert.Empty(f.Native.InventoryCalls);

        void Restore(TimberbornWildfirePersistenceSnapshot snapshot)
        {
            using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareNativeRestore(
                snapshot, sim => new(sim), f.CaptureLifecycle, f.Effects, f.Guard);
        }
    }

    [Fact]
    public void HarvestChecksFindReturningTreesAmongUnsortedBindingsAndAbsentOwners()
    {
        var live = ObserveBodies([Tree(C, 5), Tree(A, 3), Tree(B, 4)]);
        var missing = ObserveBodies([Tree(A, 3), Tree(C, 5)]);
        TimberbornMaterialSlotBinding ground = new(new(0, 0, 0), 1);
        TimberbornMaterialSlotBinding harvest = new(new(0, 0, 0), 2, 1);
        TimberbornMaterialBindingSnapshot bindings = new(2, 4,
            [new(C, 3, 2, [ground]), new(B, 2, 3, [ground, harvest]), new(A, 1, 2, [ground])]);
        TimberbornOwnedRemnantValidation.RequireRetainedHarvestState(bindings, missing);
        Assert.Throws<NotSupportedException>(() =>
            TimberbornOwnedRemnantValidation.RequireRetainedHarvestState(bindings, live));
        foreach (var id in new[] { A, B, C })
        {
            var one = bindings with { Entities = [new(id, 1, 3, [ground, harvest])] };
            Assert.Throws<NotSupportedException>(() =>
                TimberbornOwnedRemnantValidation.RequireRetainedHarvestState(one, live));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HarvestIndexChecksCurrentEvidenceEvenAfterTheStockOwnerRetires(bool retire)
    {
        using var f = new Fixture([HarvestTree(true, 4)]);
        f.Current = HarvestObservation(4);
        f.Native.InventoryAvailable.Add(A);
        f.Native.Amounts[A] = 4;
        if (retire)
        {
            f.Native.Live.Remove(A);
            f.Current = ObserveBodies([]);
            Assert.NotNull(f.LifecycleStep());
        }

        var saved = f.Save().OwnedMaterial!;
        var bindings = saved.Bindings;
        var history = saved.History!;
        Assert.Equal(retire ? OwnedBodyRetention.RetiredNativeOwner : OwnedBodyRetention.RetainedBody,
            Assert.Single(history.Owners).Retention);
        var index = new OwnedHistoryAssociation(history, bindings);
        index.RequireRetainedHarvestState(bindings, ObserveBodies([]));
        index.RequireRetainedHarvestState(bindings, HarvestObservation(0));
        var standing = ObserveBodies([HarvestTree(false, 2)]);
        Assert.Throws<NotSupportedException>(() => index.RequireRetainedHarvestState(bindings, standing));
        Assert.Throws<InvalidOperationException>(() => index.RequireRetainedHarvestState(bindings with { }, standing));
    }

    [Fact]
    public void InitialHarvestStockOwnsOnlyPresentWoodWithoutInventingPriorTreeFuelOrDamage()
    {
        using var f = new Fixture([HarvestTree(true, 4)]);
        f.Current = HarvestObservation(4); f.Native.InventoryAvailable.Add(A); f.Native.Amounts[A] = 4;
        var initial = f.SaveCurrent(); var owned = initial.OwnedMaterial!; var simulation = owned.CaptureSimulation();
        Assert.Equal(0, owned.History!.Owners.Single().Profile!.Capacity);
        Assert.Empty(owned.History.Owners.Single().Profile!.ResourceYields);
        Assert.Empty(simulation.MaterialAuthority.Archives);
        Assert.Single(simulation.MaterialAuthority.KnownSlots);
        Assert.Equal(4, owned.Bindings.Entities.Single().Slots.Count);
        Assert.Equal(2, PackedCell.Fuel(simulation.Cells[3]));
        Assert.Equal(0u, simulation.TargetIds[4]); Assert.Equal(0u, simulation.TargetIds[5]);
        f.AssertCompleteRestore(initial);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 0)); Assert.NotNull(f.LifecycleStep());
        Assert.Equal(3, f.Native.Amounts[A]); Assert.Empty(f.Native.TreeCalls);
        f.Current = HarvestObservation(3);
        var burned = f.SaveCurrent(); Assert.Equal(initial.Consequences.BurnDamageStates, burned.Consequences.BurnDamageStates);
        f.AssertCompleteRestore(burned);
        f.Current = HarvestObservation(0); f.Native.Amounts[A] = 0; Assert.NotNull(f.LifecycleStep());
        var collected = f.SaveCurrent();
        Assert.Single(collected.OwnedMaterial!.CaptureSimulation().MaterialAuthority.Archives);
        Assert.Equal(0u, collected.OwnedMaterial.CaptureSimulation().TargetIds[3]);
        f.AssertCompleteRestore(collected);
    }

    [Fact]
    public void RemnantReuseRequiresTheSameStockAndLifecycleRowsEvenWhenLayoutMatches()
    {
        var initial = HarvestObservation(4);
        var partial = HarvestObservation(2);
        var same = new TimberbornOwnedRestoreObservation(initial.CurrentWorld, initial.RetainedBodies, initial.States);
        Assert.True(initial.SharesRemnants(same));
        Assert.False(initial.SharesRemnants(ObserveBodies([])));
        Assert.False(initial.SharesRemnants(new(initial.CurrentWorld, initial.RetainedBodies, partial.States)));
        Assert.False(initial.SharesRemnants(new(partial.CurrentWorld, partial.RetainedBodies, initial.States)));

        var standing = ObserveBodies([HarvestTree(false, 2)]);
        Assert.False(initial.SharesRemnants(standing));
        Assert.False(standing.SharesRemnants(initial));
        Assert.True(standing.SharesRemnants(ObserveBodies([HarvestTree(false, 1)])));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RemnantDamageFollowsTheExactTreeAcrossRetirementAndUnorderedSaves(bool partial, bool published)
    {
        using var f = new Fixture([Tree(A, 3)]);
        var profile = Assert.Single(f.Save().OwnedMaterial!.History!.Owners).Profile!;
        var retired = new OwnedConsequenceOwner(A, NativeBurnTargetFamily.Tree, OwnedBodyRetention.RetiredNativeOwner, null);
        var standing = new OwnedConsequenceOwner(B, NativeBurnTargetFamily.Tree, OwnedBodyRetention.RetainedBody, profile);
        var burned = new OwnedConsequenceOwner(C, NativeBurnTargetFamily.Tree, OwnedBodyRetention.RetainedBody, profile);
        var history = new TimberbornOwnedConsequenceSnapshot([retired, standing, burned],
            [new(A, 0, false, false, false, OwnedCharredPresentation.None),
             new(B, 0, false, false, false, OwnedCharredPresentation.None),
             new(C, 2, false, true, true, OwnedCharredPresentation.BurnedLeftover)], []);
        var observed = ObserveBodies(partial ? [Tree(C, 5, false)] : [Tree(B, 4), Tree(C, 5, false)]);
        var stump = new TimberbornRetainedBodyObservation(C, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, []);
        var current = new TimberbornOwnedRestoreObservation(observed.CurrentWorld, observed.RetainedBodies,
            partial ? [stump] : [observed.States[0], stump]);
        var other = new TimberbornBurnDamagePersistenceEntry(standing.TargetKey.StableId, 0, 0);
        var complete = new TimberbornBurnDamagePersistenceEntry(burned.TargetKey.StableId, profile.Capacity, 1);
        void Check(params TimberbornBurnDamagePersistenceEntry[] rows) =>
            TimberbornOwnedRemnantValidation.RequireSupported(current, history,
                new(published ? new PublishedRows<TimberbornBurnDamagePersistenceEntry>(rows) : rows.ToList()));

        Check(other, complete);
        Check(complete, other);
        Assert.Throws<NotSupportedException>(() => Check(other with { DamageTaken = profile.Capacity },
            complete with { DamageTaken = profile.Capacity - 1 }));
        Assert.Throws<NotSupportedException>(() => Check(other));
        Assert.Throws<ArgumentException>(() => Check(other, complete, complete));
        Assert.Throws<ArgumentException>(() => Check(complete, complete));
    }

    [Fact]
    public void RemnantChecksAllWoodEvenWithoutAnUnambiguousPrimaryYield()
    {
        using var f = new Fixture([Tree(A, 3)]);
        var history = f.Save().OwnedMaterial!.History!;
        var fruit = new TimberbornNamedYieldMaterial(TimberbornCapturedYieldRole.Gatherable,
            "Fruit", "PineResin", 1, "PineResin", 1, false, true);
        var empty = new TimberbornNamedYieldMaterial(TimberbornCapturedYieldRole.Cuttable,
            "Wood", "Log", 0, "Log", 2, false, false);
        var full = new TimberbornNamedYieldMaterial(TimberbornCapturedYieldRole.Cuttable,
            "OtherWood", "Log", 1, "Log", 2, false, true);

        HashSet<Guid> Read(params TimberbornNamedYieldMaterial[] yields)
        {
            var body = new TimberbornInitialMaterialBody(A, "Pine", TimberbornInitialBodyShape.Tree,
                Tree(A, 3).Footprint, yields, [], null);
            var current = new TimberbornOwnedRestoreObservation(f.Current.CurrentWorld, [body],
                [new(A, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, [], supportsEmptyTreeRemnant: true)]);
            return TimberbornOwnedRemnantValidation.CaptureDetachedHarvests(current, history, (_, _) => 0);
        }

        Assert.Equal(A, Assert.Single(Read(empty, fruit)));
        Assert.Throws<NotSupportedException>(() => Read(empty, fruit, full));
    }

    [Fact]
    public void PartialRemnantReadUsesTheOriginalOwnerAndProgressAcrossGaps()
    {
        using var f = new Fixture([Tree(A, 3), Building(B, 4), Tree(C, 5)]);
        var original = f.Save().OwnedMaterial!.History!;
        var retired = new OwnedConsequenceOwner(A, NativeBurnTargetFamily.Tree, OwnedBodyRetention.RetiredNativeOwner, null);
        var history = new TimberbornOwnedConsequenceSnapshot([original.Owners[2], retired, original.Owners[1]],
            [new(C, 2, false, true, true, OwnedCharredPresentation.BurnedLeftover), original.Natural[0]], []);

        HashSet<Guid> Read(Guid id)
        {
            var tree = ObserveBodies([Tree(id, 5, false)]);
            var current = new TimberbornOwnedRestoreObservation(tree.CurrentWorld, tree.RetainedBodies,
                [new(id, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, [])]);
            return TimberbornOwnedRemnantValidation.CaptureDetachedHarvests(current, history, (owner, body) =>
            {
                Assert.Equal((2, 0), (owner, body));
                return history.Owners[owner].Profile!.Capacity;
            });
        }

        Assert.Empty(Read(C));
        Assert.Throws<NotSupportedException>(() => Read(A));
        Assert.Throws<NotSupportedException>(() => Read(B));
        Assert.Throws<NotSupportedException>(() => Read(new Guid("00000000-0000-0000-0000-000000000004")));
    }

    [Fact]
    public void AChangedDamageLedgerInvalidatesAReusedBurnedRemnant()
    {
        using var f = new Fixture([ThreeCellTree()]);
        f.Native.TreeYieldReceipt = 2;
        for (int cell = 3; cell <= 5; cell++) f.Session.Simulator.RegisterChange(new(cell, SetFuel: 0));
        Assert.NotNull(f.LifecycleStep());
        f.Current = ObserveTreeRemnant();
        for (int i = 0; i < 4; i++) Assert.NotNull(f.LifecycleStep());
        var burned = Assert.Single(f.Session.Damage.CaptureState());
        Assert.Equal(24, burned.DamageTaken);
        f.Session.Damage.RestoreState([burned with { DamageTaken = 23 }]);
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        Assert.False(f.Guard.IsIndeterminate);
        f.Session.Damage.RestoreState([burned]);
        Assert.NotNull(f.LifecycleStep());
    }

    [Fact]
    public void RepeatedRemnantChecksCannotHideTheLastLogOrRestoreSpentFuel()
    {
        using var f = new Fixture([HarvestTree(false, 0)]);
        f.Current = HarvestObservation(4);
        f.Native.InventoryAvailable.Add(A);
        f.Native.Amounts[A] = 4;
        for (int i = 0; i < 4; ++i) Assert.NotNull(f.LifecycleStep());
        var stocked = f.Session.Simulator.CaptureSnapshot();
        Assert.NotEqual(0u, stocked.TargetIds[3]);
        f.Current = HarvestObservation(0);
        f.Native.Amounts[A] = 0;
        for (int i = 0; i < 4; ++i) Assert.NotNull(f.LifecycleStep());
        var empty = f.SaveCurrent();
        var simulation = empty.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(0u, simulation.TargetIds[3]);
        Assert.Equal(stocked.MaterialAuthority.Archives.Length + 1, simulation.MaterialAuthority.Archives.Length);
        f.AssertCompleteRestore(empty);
    }

    [Fact]
    public void NewlyCutTreeKeepsItsRowButStillRequiresAMaterialHandoff()
    {
        var standing = ObserveBodies([HarvestTree(false, 0)]).CurrentWorld;
        var harvested = HarvestObservation(4).CurrentWorld;
        var stump = harvested.Bodies[0];
        var roles = harvested.InventoryDeclarations!.Bodies[0];
        var next = standing.RefreshBodies([new(0, stump, roles)]);
        Assert.NotNull(next);
        Assert.True(next.SameReadings(harvested));
        Assert.Equal(MaterialLayoutChange.Harvest, standing.CompareLayout(next));
        Assert.False(standing.Bodies[0].IsHarvestedTree);
        Assert.Null(standing.RefreshBodies([new(0, stump, new(A, []))]));
        Assert.Null(standing.RefreshBodies([new(0, HarvestTree(true, 0), roles)]));

        var shorter = new TimberbornInitialMaterialBody(A, "Pine", TimberbornInitialBodyShape.Tree,
            stump.Footprint.Take(1), stump.Yields, stump.Inventories, null, isHarvestedTree: true);
        var changedYield = new TimberbornInitialMaterialBody(A, "Pine", TimberbornInitialBodyShape.Tree,
            stump.Footprint, [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", 0, "Log", 7, false, false)],
            stump.Inventories, null, isHarvestedTree: true);
        Assert.Null(standing.RefreshBodies([new(0, shorter, roles)]));
        Assert.Null(standing.RefreshBodies([new(0, changedYield, roles)]));
    }

    [Fact]
    public void HarvestRefreshArchivesTheStandingTreeAndChecksTheNewStack()
    {
        var tree = HarvestTree(false, 0);
        var standing = ObserveBodies([tree]);
        var cut = HarvestObservation(4).CurrentWorld;
        var next = standing.CurrentWorld.RefreshBodies([new(0, cut.Bodies[0], cut.InventoryDeclarations!.Bodies[0])])!;
        using var f = new Fixture(standing);
        f.Native.InventoryAvailable.Add(A);
        f.Native.Amounts[A] = 4;
        f.LifecycleStep();
        f.Current = new(next, (_, roles) => new(roles, TimberbornInitialCaptureExclusion.TreeLeftover,
            true, true, null, false, supportsEmptyTreeRemnant: false, supportsHarvestedTreeStock: true));
        f.LifecycleStep();
        var saved = f.Save();
        var field = saved.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(3, field.MaterialAuthority.Archives.Length);
        Assert.Equal(2, PackedCell.Fuel(field.Cells[3]));
        Assert.Equal(0u, field.TargetIds[4]);
        Assert.Equal(0u, field.TargetIds[5]);
        Assert.Empty(f.Native.InventoryCalls);
        f.AssertCompleteRestore(saved);
    }

    [Fact]
    public void PartialLogPickupRefreshesTheReadButAnEmptyPhysicalStackRequiresNewAdmission()
    {
        var original = HarvestObservation(4).CurrentWorld;
        var partial = HarvestObservation(2).CurrentWorld;
        var roles = partial.InventoryDeclarations!.Bodies[0];
        var refreshed = original.RefreshBodies([new(0, partial.Bodies[0], roles)]);
        Assert.NotNull(refreshed);
        Assert.True(refreshed.SameReadings(partial));
        Assert.False(original.SameReadings(refreshed));
        Assert.True(original.SameReadings(HarvestObservation(4).CurrentWorld));
        Assert.Null(refreshed.RefreshBodies([new(0, HarvestTree(true, 0), roles)]));
        Assert.Null(refreshed.RefreshBodies([new(0, HarvestTree(false, 2), roles)]));
        var standing = ObserveBodies([HarvestTree(false, 2)]).CurrentWorld;
        Assert.Null(standing.RefreshBodies([new(0, partial.Bodies[0], roles)]));
    }

    [Fact]
    public void ACollectedLogStackKeepsTheCapturedOrderButStillDetachesAndArchivesItsFuel()
    {
        var previous = HarvestObservation(2).CurrentWorld;
        var stocked = previous.Bodies[0];
        var roles = previous.InventoryDeclarations!.Bodies[0];
        var stump = new TimberbornInitialMaterialBody(A, stocked.SpecId, stocked.Shape,
            stocked.Footprint, stocked.Yields, [], null, isHarvestedTree: true);
        Assert.Null(previous.RefreshBodies([new(0, stump, new(A, []))]));
        var refreshed = previous.RefreshBodies([new(0, stump, roles)]);
        Assert.NotNull(refreshed);
        Assert.Same(previous.InventoryDeclarations, refreshed.InventoryDeclarations);
        Assert.Single(previous.Bodies[0].Inventories);
        Assert.Empty(refreshed.Bodies[0].Inventories);
        Assert.Equal(MaterialLayoutChange.Inventory, previous.CompareLayout(refreshed));
        Assert.Null(refreshed.RefreshBodies([new(0, stocked, roles)]));

        using var f = new Fixture(Observe(previous));
        f.Native.InventoryAvailable.Add(A);
        f.Native.Amounts[A] = 2;
        f.LifecycleStep();
        var before = f.Save();
        var registry = f.Session.Registry;
        f.Native.Amounts[A] = 0;
        f.Current = new(refreshed, (_, declarations) => new(declarations, TimberbornInitialCaptureExclusion.TreeLeftover,
            true, true, null, false, supportsEmptyTreeRemnant: false, supportsHarvestedTreeStock: true));
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        Assert.Same(registry, f.Session.Registry);

        f.Current = Observe(refreshed);
        f.AfterCapture = () => f.Current = Observe(previous);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Same(registry, f.Session.Registry);
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(before), TimberbornWildfirePersistenceCodec.Encode(f.Save()));

        f.AfterCapture = null;
        f.Current = Observe(refreshed);
        f.LifecycleStep();
        Assert.NotSame(registry, f.Session.Registry);
        var saved = f.Save();
        var field = saved.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(0u, field.TargetIds[3]);
        Assert.Single(field.MaterialAuthority.Archives);
        f.AssertCompleteRestore(saved);

        static TimberbornOwnedRestoreObservation Observe(TimberbornInitialWorldCapture world) =>
            new(world, (body, declarations) => new(declarations, TimberbornInitialCaptureExclusion.TreeLeftover,
                true, true, null, false, supportsEmptyTreeRemnant: !body.HasCapturedStock(), supportsHarvestedTreeStock: true));
    }

    [Fact]
    public void PartialHaulPreservesSpentHarvestFuelButEmptyingDetachesIt()
    {
        using var f = new Fixture([HarvestTree(true, 4)]);
        f.Current = HarvestObservation(4);
        f.Native.InventoryAvailable.Add(A);
        f.Native.Amounts[A] = 4;
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 0));
        f.LifecycleStep();
        var registry = f.Session.Registry;
        f.Current = HarvestObservation(3);
        f.LifecycleStep();
        Assert.Same(registry, f.Session.Registry);
        var spent = f.Save().OwnedMaterial!.CaptureSimulation();
        Assert.Equal(0, PackedCell.Fuel(spent.Cells[3]));
        Assert.NotEqual(0u, spent.TargetIds[3]);
        f.Current = HarvestObservation(0);
        f.Native.Amounts[A] = 0;
        f.LifecycleStep();
        Assert.NotSame(registry, f.Session.Registry);
        var empty = f.Save();
        Assert.Equal(0u, empty.OwnedMaterial!.CaptureSimulation().TargetIds[3]);
        Assert.Single(empty.OwnedMaterial.CaptureSimulation().MaterialAuthority.Archives);
        f.AssertCompleteRestore(empty);
    }

    [Fact]
    public void RetainedTreeCanProveHarvestFromItsObservedStockAlone()
    {
        using var f = new Fixture([HarvestTree(false, 0)]);
        var source = HarvestTree(true, 4);
        var retained = new TimberbornInitialMaterialBody(A, source.SpecId, source.Shape,
            source.Footprint, source.Yields, source.Inventories, null);
        var current = ObserveBodies([retained]);
        f.Current = new(current.CurrentWorld, [retained], HarvestObservation(4).States);
        f.Native.InventoryAvailable.Add(A);
        f.Native.Amounts[A] = 4;
        Assert.Empty(f.Current.CaptureFreshEligibleOwners());
        Assert.NotNull(f.LifecycleStep());
        Assert.Equal(2, PackedCell.Fuel(f.Session.Simulator.CaptureSnapshot().Cells[3]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewlyObservedHarvestStockRequiresExplicitHarvestEvidence(bool harvested)
    {
        using var f = new Fixture([Tree(A, 3)]);
        var source = HarvestTree(true, 4);
        var harvest = new TimberbornInitialMaterialBody(C, source.SpecId, source.Shape,
            [new(new(0, 0, 0), 5), new(new(0, 0, 1), 1), new(new(0, 0, 2), 2)],
            source.Yields, source.Inventories, null, isHarvestedTree: harvested);
        var current = ObserveBodies([Tree(A, 3), harvest]);
        f.Current = new(current.CurrentWorld, current.RetainedBodies, current.States.Select(state => state.EntityId == C ?
            new(C, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, [HarvestInventory], supportsHarvestedTreeStock: true) : state));
        f.Native.Live.Add(C);
        if (!harvested)
        {
            var error = Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
            Assert.Contains("first-activation", error.Message);
            return;
        }
        Assert.NotNull(f.LifecycleStep());
        var saved = f.SaveCurrent(); var owned = saved.OwnedMaterial!;
        Assert.Equal(0, owned.History!.Owners.Single(owner => owner.EntityId == C).Profile!.Capacity);
        Assert.Equal(2, PackedCell.Fuel(owned.CaptureSimulation().Cells[5]));
        Assert.Equal(4, owned.Bindings.Entities.Single(binding => binding.EntityId == C).Slots.Count);
        Assert.Empty(owned.CaptureSimulation().MaterialAuthority.Archives);
        f.AssertCompleteRestore(saved);
    }

    [Fact]
    public void HarvestStockGetsDistinctGroundMaterialAndBurnsInventoryWithoutChangingOriginalTreeHistory()
    {
        var original = HarvestTree(false, 0);
        using var f = new Fixture([original]);
        var before = f.Save();
        f.Native.InventoryAvailable.Add(A); f.Native.Amounts[A] = 4;
        f.Current = HarvestObservation(4);
        Assert.NotNull(f.LifecycleStep());
        var harvested = f.SaveCurrent();
        var simulation = harvested.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(3, simulation.MaterialAuthority.Archives.Length);
        Assert.Equal(2, PackedCell.Fuel(simulation.Cells[3]));
        Assert.Equal(0u, simulation.TargetIds[4]); Assert.Equal(0u, simulation.TargetIds[5]);
        var slots = harvested.OwnedMaterial.Bindings.Entities.Single().Slots;
        Assert.Equal(4, slots.Count); Assert.Equal(1u, slots.Single(slot => slot.SlotId == simulation.SlotIds[3]).MaterialGeneration);
        Assert.All(simulation.MaterialAuthority.Archives, archive => Assert.Equal(8u, archive.PackedCell & 15));
        f.AssertCompleteRestore(harvested);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 1)); Assert.NotNull(f.LifecycleStep());
        var partial = f.SaveCurrent();
        Assert.Single(partial.OwnedMaterial!.History!.StorageCredits);
        Assert.Equal(4, f.Native.Amounts[A]);
        f.AssertCompleteRestore(partial);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 0)); Assert.NotNull(f.LifecycleStep());
        Assert.Equal(3, f.Native.Amounts[A]); Assert.Single(f.Native.InventoryCalls); Assert.Empty(f.Native.TreeCalls);
        f.Current = HarvestObservation(3);
        Assert.NotNull(f.LifecycleStep());
        var spent = f.SaveCurrent();
        Assert.Equal(0, PackedCell.Fuel(spent.OwnedMaterial!.CaptureSimulation().Cells[3]));
        Assert.Equal(before.Consequences.BurnDamageStates, spent.Consequences.BurnDamageStates);
        Assert.Equivalent(before.OwnedMaterial!.History!.Natural, spent.OwnedMaterial.History!.Natural);
        f.AssertCompleteRestore(spent);
        f.Current = ObserveBodies([original]);
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(spent), TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        f.Current = HarvestObservation(0); f.Native.Amounts[A] = 0;
        Assert.NotNull(f.LifecycleStep());
        var collected = f.SaveCurrent();
        Assert.Equal(0u, collected.OwnedMaterial!.CaptureSimulation().TargetIds[3]);
        Assert.Equal(4, collected.OwnedMaterial.CaptureSimulation().MaterialAuthority.Archives.Length);
        f.AssertCompleteRestore(collected);
    }

    private static readonly TimberbornInventoryDeclaration HarvestInventory = new(TimberbornNativeInventoryRole.GoodStack, "GoodStack");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnprovedOrChangingHarvestCannotPublishNewMaterial(bool changesLate)
    {
        using var f = new Fixture([HarvestTree(false, 0)]);
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        f.Current = HarvestObservation(4);
        var observed = f.Current;
        if (changesLate) f.AfterCapture = () => f.Current = HarvestObservation(3);
        else f.Current = new(observed.CurrentWorld, observed.RetainedBodies,
            [new(A, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, [HarvestInventory])]);
        if (changesLate) Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        else Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.Equal(0, f.Session.Simulator.Uploads); Assert.Empty(f.Native.InventoryCalls);
        Assert.False(f.Guard.IsIndeterminate);
    }

    private static TimberbornInitialMaterialBody HarvestTree(bool harvested, int stock) => new(A, "Pine", TimberbornInitialBodyShape.Tree,
        ThreeCellTree().Footprint, [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", harvested ? 0 : 2, "Log", 2, false, !harvested)],
        [new(HarvestInventory, true, stock > 0 ? [new("Log", stock)] : [])], null, isHarvestedTree: harvested);

    private static TimberbornOwnedRestoreObservation HarvestObservation(int stock)
    {
        var body = HarvestTree(true, stock); var current = ObserveBodies([body]);
        return new(current.CurrentWorld, [body], [new(A, TimberbornInitialCaptureExclusion.TreeLeftover, true, true,
            [HarvestInventory], supportsEmptyTreeRemnant: stock == 0, supportsHarvestedTreeStock: true)]);
    }
}
