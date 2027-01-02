using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedAccountingCaptureTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EarlierRetiredOwnerKeepsItsWitnessOnlyInCompleteSaves(bool complete)
    {
        var saved = new OwnedNativeRestoreFixture().Consumer.CaptureHistory();
        var live = saved.Owners.Single();
        var retired = new OwnedConsequenceOwner(Guid.Parse("00000000-0000-0000-0000-000000000001"),
            live.Family, OwnedBodyRetention.RetiredNativeOwner, null);
        var body = OwnedNativeRestoreFixture.Facts(5);
        var former = new TimberbornInitialMaterialBody(retired.EntityId, body.SpecId, body.Shape,
            body.Footprint, body.Yields, body.Inventories, null);
        var definitions = complete ? OwnedNativeDefinitionSet.WithInventoryDeclarations([
            OwnedNativeDefinitionWitness.Capture(body, []), OwnedNativeDefinitionWitness.Capture(former, [])])
            : saved.NativeDefinitions!;
        var history = new TimberbornOwnedConsequenceSnapshot([live, retired],
            [saved.Natural.Single(), new(retired.EntityId, 0, false, false, false, OwnedCharredPresentation.None)],
            [], definitions);
        var restored = complete
            ? TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(new(1, 1, 1), history,
                new([]), [body], new([new(live.EntityId, [])]))
            : TimberbornBurnDamageService.CreateFromSavedOwnedDefinitions(new(1, 1, 1), history, new([]), [body]);
        Assert.Equal(live.TargetKey, Assert.Single(restored.States).Key);
        Assert.Equal(live.EntityId, definitions.Get(live.EntityId).EntityId);
        Assert.Throws<ArgumentException>(() => definitions.Get(Guid.Empty));
        if (complete) Assert.Equal(retired.EntityId, definitions.Get(retired.EntityId).EntityId);
        else Assert.Throws<ArgumentException>(() => definitions.Get(retired.EntityId));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0, 1, 2, 3)]
    [InlineData(0, 3, 1)]
    [InlineData(3, 2, 1, 0)]
    public void RepeatedCropNamesKeepIndependentDamageLocationsAndDifferentAccountingYields(params int[] ledgerOrder)
    {
        var grid = new FireGrid(4, 1, 1);
        int[] amounts = [5, 5, 2, 5];
        var owners = amounts.Select((amount, i) =>
        {
            var fixture = new OwnedNativeRestoreFixture(amount);
            var profile = fixture.Consumer.CaptureHistory().Owners.Single().Profile;
            return new OwnedConsequenceOwner(new Guid(i + 1, 0, 0, new byte[8]), NativeBurnTargetFamily.Crop,
                OwnedBodyRetention.RetainedBody, profile);
        }).ToArray();
        var facts = owners.Select((owner, index) =>
        {
            var source = OwnedNativeRestoreFixture.Facts(amounts[index]);
            return new TimberbornInitialMaterialBody(owner.EntityId, source.SpecId, source.Shape,
                [new(new(0, 0, 0), 3 - index)], source.Yields, source.Inventories, null);
        }).ToArray();
        var history = new TimberbornOwnedConsequenceSnapshot(owners,
            owners.Select(o => new OwnedNaturalProgress(o.EntityId, 0, false, false, false, OwnedCharredPresentation.None)),
            [], new OwnedNativeDefinitionSet(facts.Select(OwnedNativeDefinitionWitness.Capture)));
        var damage = new TimberbornConsequencePersistenceSnapshot(ledgerOrder.Select(i =>
            new TimberbornBurnDamagePersistenceEntry(owners[i].TargetKey.StableId, i + 1, (uint)i + 7)).ToArray());
        var restored = TimberbornBurnDamageService.CreateFromSavedOwnedDefinitions(grid, history, damage, facts.Reverse().ToArray());
        for (int i = 0; i < owners.Length; i++)
        {
            var state = restored.States[owners[i].TargetKey];
            Assert.Equal(amounts[i] * 3, state.DamageCapacity);
            Assert.Equal(3 - i, Assert.Single(state.OwnedCellIndices));
            Assert.Equal(ledgerOrder.Contains(i) ? i + 1 : 0, state.DamageTaken);
            Assert.Equal(ledgerOrder.Contains(i) ? (uint)i + 7 : 0u, state.LastDamagedTick);
            Assert.Equal(owners[i].TargetKey, restored.TargetKeyByCellIndex[3 - i]);
        }
        Assert.NotSame(restored.States[owners[0].TargetKey].AccountedResourceIds,
            restored.States[owners[1].TargetKey].AccountedResourceIds);
    }

    [Fact]
    public void ARefreshedLedgerKeepsHitsWithoutSharingLaterDamageOrRegistrations()
    {
        var fixture = new OwnedNativeRestoreFixture();
        var saved = fixture.Consumer.CaptureHistory();
        var id = OwnedNativeRestoreFixture.Id;
        var key = OwnedNativeRestoreFixture.Key;
        var body = OwnedNativeRestoreFixture.Facts(5);
        var role = new TimberbornBodyInventoryDeclarations(id, []);
        var history = new TimberbornOwnedConsequenceSnapshot(saved.Owners, saved.Natural, [],
            OwnedNativeDefinitionSet.WithInventoryDeclarations([OwnedNativeDefinitionWitness.Capture(body, [])]));
        var world = TimberbornInitialWorldCapture.FromOrdered(new[] { body }, b => b, _ => role,
            [], [], new(fixture.Grid, [], [], []));
        var first = TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(fixture.Grid, history,
            new([]), world.Bodies, world.InventoryDeclarations!);
        first.ApplyDamage(9, [TimberbornFireCellDeltaDecision.FromDelta(fixture.Delta(4))]);
        Assert.Single(first.LastAppliedEventsByTargetKey);
        var prior = Observe(world);
        var updated = Observe(world.RefreshBodies([new(0, OwnedNativeRestoreFixture.Facts(2), role)])!);
        var second = first.CopyForRefresh(history, prior, updated);
        Assert.NotNull(second);
        Assert.Same(first.TargetKeyByCellIndex, second.TargetKeyByCellIndex);
        Assert.NotSame(first.States, second.States);
        Assert.Empty(second.LastAppliedEventsByTargetKey);
        Assert.Equal(4, second.States[key].DamageTaken);
        Assert.Equal(9u, second.States[key].LastDamagedTick);
        second.RestoreState([second.States[key].ToSnapshot() with { DamageTaken = 1 }]);
        Assert.Equal(1, second.States[key].DamageTaken);
        Assert.Equal(4, first.States[key].DamageTaken);
        Assert.True(second.SuspendTarget(key));
        Assert.Empty(second.TargetKeyByCellIndex);
        Assert.Equal(key, first.TargetKeyByCellIndex[0]);

        var sibling = Observe(world.RefreshBodies([new(0, OwnedNativeRestoreFixture.Facts(1), role)])!);
        Assert.Null(first.CopyForRefresh(history, updated, sibling));
        var independent = new TimberbornOwnedRestoreObservation(updated.CurrentWorld, updated.RetainedBodies, updated.States);
        Assert.Null(first.CopyForRefresh(history, prior, independent));
        Assert.True(first.SuspendTarget(key));
        Assert.Null(first.CopyForRefresh(history, prior, updated));

        static TimberbornOwnedRestoreObservation Observe(TimberbornInitialWorldCapture capture) =>
            new(capture, (_, declaration) => new(declaration, null, false, false, null, true, false, false));
    }

    [Fact]
    public void StagedRebuildSharesOnlyPristineVerifiedStatesAndAppliesTheCurrentLedger()
    {
        var f = new OwnedNativeRestoreFixture(5);
        var id = OwnedNativeRestoreFixture.Id;
        var key = OwnedNativeRestoreFixture.Key;
        var grid = new FireGrid(2, 1, 1);
        var body = OwnedNativeRestoreFixture.Facts(5);
        var saved = f.Consumer.CaptureHistory();
        var declarations = new TimberbornInventoryDeclarationCapture([new(id, [])]);
        var history = new TimberbornOwnedConsequenceSnapshot(saved.Owners, saved.Natural, [],
            OwnedNativeDefinitionSet.WithInventoryDeclarations([OwnedNativeDefinitionWitness.Capture(body, [])]));
        TimberbornBurnDamageService Stage(TimberbornInitialMaterialBody current, int amount,
            TimberbornBurnDamageService? previous = null) =>
            TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(grid, history,
                new([new(key.StableId, amount, amount == 0 ? 0u : 9u)]), [current], declarations, previous);

        var first = Stage(body, 0);
        var injured = Stage(body, 4, first);
        var clean = Stage(body, 0, injured);
        Assert.Same(first.TargetKeyByCellIndex, injured.TargetKeyByCellIndex);
        Assert.Same(first.TargetKeyByCellIndex, clean.TargetKeyByCellIndex);
        Assert.Same(first.LastRegistrationSummary, clean.LastRegistrationSummary);
        Assert.NotSame(first.States, injured.States);
        Assert.Throws<NotSupportedException>(() =>
            ((IDictionary<int, TimberbornBurnDamageTargetKey>)first.TargetKeyByCellIndex).Clear());
        Assert.Same(first.States[key], clean.States[key]);
        Assert.NotSame(first.States[key], injured.States[key]);
        Assert.Equal(4, injured.States[key].DamageTaken);
        Assert.Equal(9u, injured.States[key].LastDamagedTick);
        Assert.Equal(0, first.States[key].DamageTaken);

        var moved = new TimberbornInitialMaterialBody(id, body.SpecId, body.Shape,
            [new(new(0, 0, 0), 1)], body.Yields, body.Inventories, null);
        var next = Stage(moved, 4, injured);
        Assert.NotSame(injured.TargetKeyByCellIndex, next.TargetKeyByCellIndex);
        Assert.Equal(key, next.TargetKeyByCellIndex[1]);
        Assert.Equal(1, Assert.Single(next.States[key].OwnedCellIndices));
        Assert.Equal(0, Assert.Single(injured.States[key].OwnedCellIndices));
        Assert.Equal(4, next.States[key].DamageTaken);
        Assert.Throws<ArgumentException>(() => Stage(OwnedNativeRestoreFixture.Facts(5, declared: 6), 4, injured));
        Assert.True(injured.HasRestoredAccounting(history.Owners));
        Assert.False(injured.HasRestoredAccounting(history.Owners.ToArray()));
        Assert.Throws<NotSupportedException>(() =>
            ((IDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>)injured.States).Clear());
        Assert.True(injured.SuspendTarget(key));
        Assert.False(injured.HasRestoredAccounting(history.Owners));
        Assert.True(clean.HasRestoredAccounting(history.Owners));
        Assert.Empty(injured.TargetKeyByCellIndex);
        Assert.Equal(key, clean.TargetKeyByCellIndex[0]);
        var active = Stage(body, 4, injured);
        Assert.Equal(key, active.TargetKeyByCellIndex[0]);
        Assert.Equal(4, active.States[key].DamageTaken);
    }

    [Fact]
    public void FirstCellQueryUsesTheOriginalRegistrationEvenAfterASiblingChanges()
    {
        var crops = Crops(3);
        var first = StageCrops(crops, [0, 0, 1], null);
        var sibling = StageCrops(crops, [0, 0, 1], first);
        Assert.True(first.SharesCellCoverageWith(sibling));
        var winner = crops[0].TargetKey;
        Assert.True(first.SuspendTarget(winner));
        Assert.True(first.RemoveTarget(crops[2].TargetKey));
        Assert.False(first.SharesCellCoverageWith(sibling));

        Assert.True(sibling.TryGetStateForCell(0, out var retained));
        Assert.Equal(winner, retained.TargetKey);
        Assert.Equal(1, sibling.LastRegistrationSummary.OverlappingCellCount);
        Assert.Equal(crops[2].TargetKey, sibling.TargetKeyByCellIndex[1]);
        Assert.Equal(crops[1].TargetKey, first.TargetKeyByCellIndex[0]);
        Assert.False(first.TryGetStateForCell(1, out _));
        Assert.Equal(0, first.LastRegistrationSummary.OverlappingCellCount);
    }

    [Fact]
    public void ChangingOnlyTheLastTargetRetainsThePrefixAndRecomputesOverlaps()
    {
        var crops = Crops(2);
        var separate = StageCrops(crops, [0, 1], null);
        var overlap = StageCrops(crops, [0, 0], separate);
        Assert.Equal(2, separate.TargetKeyByCellIndex.Count);
        Assert.Equal(1, overlap.LastRegistrationSummary.OverlappingCellCount);
        Assert.Equal(2, overlap.LastRegistrationSummary.TargetCount);
        Assert.Equal(crops[0].TargetKey, Assert.Single(overlap.TargetKeyByCellIndex).Value);
        Assert.Same(separate.States[crops[0].TargetKey], overlap.States[crops[0].TargetKey]);
    }

    [Fact]
    public void ReplantingTheSameCropInTheSameCellReplacesOnlyItsRegistration()
    {
        var crops = Crops(4);
        var previous = StageCrops([crops[0], crops[1], crops[3]], [0, 1, 2], null);
        var current = StageCrops([crops[0], crops[2], crops[3]], [0, 1, 2], previous);
        Assert.Equal(crops[1].TargetKey, previous.TargetKeyByCellIndex[1]);
        Assert.Equal(crops[2].TargetKey, current.TargetKeyByCellIndex[1]);
        Assert.Equal(crops[2].TargetKey, current.States[crops[2].TargetKey].TargetKey);
        Assert.DoesNotContain(crops[1].TargetKey, current.States.Keys);
        foreach (var crop in new[] { crops[0], crops[3] })
            Assert.Same(previous.States[crop.TargetKey], current.States[crop.TargetKey]);
    }

    [Fact]
    public void RetiringOwnersLeavesPriorAndSiblingCellLookupsIntact()
    {
        var crops = Crops(150);
        int[] cells = Enumerable.Range(0, crops.Length).ToArray();
        var first = StageCrops(crops, cells, null);
        var left = StageCrops(Retire(0), cells, first);
        var right = StageCrops(Retire(149), cells, first);
        var again = StageCrops(Retire(0), cells, left);

        Assert.True(again.SharesCellCoverageWith(left));
        Assert.False(left.SuspendTarget(crops[0].TargetKey));
        Assert.False(right.RemoveTarget(crops[149].TargetKey));
        Assert.Equal(149, left.LastRegistrationSummary.TargetCount);
        Assert.False(left.TryGetStateForCell(0, out _));
        Assert.False(right.TryGetStateForCell(149, out _));
        Assert.Equal(crops[0].TargetKey, right.TargetKeyByCellIndex[0]);
        Assert.Equal(crops[149].TargetKey, left.TargetKeyByCellIndex[149]);
        Assert.Equal(150, first.TargetKeyByCellIndex.Count);

        OwnedConsequenceOwner[] Retire(int index) => crops.Select((crop, i) => i != index ? crop :
            new OwnedConsequenceOwner(crop.EntityId, crop.Family, OwnedBodyRetention.RetiredNativeOwner, null)).ToArray();
    }

    private static OwnedConsequenceOwner[] Crops(int count)
    {
        var profile = new OwnedNativeRestoreFixture(5).Consumer.CaptureHistory().Owners.Single().Profile;
        return Enumerable.Range(1, count).Select(i => new OwnedConsequenceOwner(
            new Guid(i, 0, 0, new byte[8]), NativeBurnTargetFamily.Crop,
            OwnedBodyRetention.RetainedBody, profile)).ToArray();
    }

    private static TimberbornBurnDamageService StageCrops(OwnedConsequenceOwner[] owners, int[] cells,
        TimberbornBurnDamageService? prior)
    {
        var fact = OwnedNativeRestoreFixture.Facts(5);
        var bodies = owners.Select((o, i) => new TimberbornInitialMaterialBody(o.EntityId, fact.SpecId,
            fact.Shape, [new(new(0, 0, 0), cells[i])], fact.Yields, fact.Inventories, null)).ToArray();
        var history = new TimberbornOwnedConsequenceSnapshot(owners, owners.Select(o =>
            new OwnedNaturalProgress(o.EntityId, 0, false, false, false, OwnedCharredPresentation.None)), [],
            OwnedNativeDefinitionSet.WithInventoryDeclarations(bodies.Select(b => OwnedNativeDefinitionWitness.Capture(b, []))));
        var retained = bodies.Where((_, i) => owners[i].Retention == OwnedBodyRetention.RetainedBody).ToArray();
        var declarations = new TimberbornInventoryDeclarationCapture(retained.Select(b =>
            new TimberbornBodyInventoryDeclarations(b.EntityId, [])));
        return TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(new(cells.Length, 1, 1),
            history, new([]), retained, declarations, prior);
    }

    [Fact]
    public void ReobservedRotatedFootprintReusesOwnershipButAnyMovedSlotRebuildsIt()
    {
        var owner = new OwnedNativeRestoreFixture(5).Consumer.CaptureHistory();
        var fact = OwnedNativeRestoreFixture.Facts(5);
        TimberbornInitialMaterialBody Body(int left) => new(fact.EntityId, fact.SpecId, fact.Shape,
            [new(new(0, 0, 0), 2), new(new(1, 0, 0), left)], fact.Yields, fact.Inventories, null);
        var declarations = new TimberbornInventoryDeclarationCapture([new(fact.EntityId, [])]);
        var history = new TimberbornOwnedConsequenceSnapshot(owner.Owners, owner.Natural, [],
            OwnedNativeDefinitionSet.WithInventoryDeclarations([OwnedNativeDefinitionWitness.Capture(Body(1), [])]));
        TimberbornBurnDamageService Stage(int left, TimberbornBurnDamageService? previous = null) =>
            TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(new(3, 1, 1), history,
                new([]), [Body(left)], declarations, previous);
        var first = Stage(1);
        var repeated = Stage(1, first);
        var moved = Stage(0, repeated);
        Assert.Same(first.TargetKeyByCellIndex, repeated.TargetKeyByCellIndex);
        Assert.NotSame(repeated.TargetKeyByCellIndex, moved.TargetKeyByCellIndex);
        Assert.Equal([1, 2], repeated.TargetKeyByCellIndex.Keys.Order());
        Assert.Equal([0, 2], moved.TargetKeyByCellIndex.Keys.Order());
    }

    [Fact]
    public void GroupedRestoreChecksTheCatalogAndExposesOnlyReadOnlyOwnedCollections()
    {
        var fixture = new OwnedNativeRestoreFixture(5);
        var history = fixture.Consumer.CaptureHistory();
        var owner = history.Owners.Single();
        var profile = owner.Profile!;
        var facts = OwnedNativeRestoreFixture.Facts(5);
        TimberbornBurnDamageService Restore(TimberbornOwnedConsequenceSnapshot snapshot) =>
            TimberbornBurnDamageService.CreateFromSavedOwnedDefinitions(new(1, 1, 1), snapshot, new([]), [facts]);
        var restored = Restore(history);
        var state = restored.States[owner.TargetKey];
        Assert.Same(profile, restored.CaptureOwnedProfile(owner.TargetKey));
        Assert.Same(state.OwnedCellIndices, ((System.Collections.ICollection)state.OwnedCellIndices).SyncRoot);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)state.OwnedCellIndices)[0] = 2);
        Assert.Throws<NotSupportedException>(() => ((IList<string>)state.AccountedResourceIds)[0] = "Log");

        var changed = new OwnedBodyAccountingProfile(profile.SpecId, profile.TargetKind, profile.MaterialKind,
            profile.Capacity + 1, profile.FuelValue, profile.Flammability, profile.MissingResources,
            profile.AccountedResources, profile.BurnableProfile, profile.ResourceYields, profile.ConstructionResources);
        var altered = new TimberbornOwnedConsequenceSnapshot([new(owner.EntityId, owner.Family, owner.Retention, changed)],
            history.Natural, history.StorageCredits, history.NativeDefinitions);
        Assert.Throws<ArgumentException>(() => Restore(altered));
    }

    [Fact]
    public void AccountingProfileReusePreservesDamageAndDetectsChangedDefinitionValues()
    {
        var key = new TimberbornBurnDamageTargetKey("tree:fixture");
        var grid = new FireGrid(1, 1, 1);
        var descriptor = new TimberbornBurnDamageDescriptor("Pine", TimberbornBurnDamageTargetKind.Tree,
            TimberbornBurnMaterialKind.Wood, [new("Log", 2)], [], TimberbornBurnableCatalog.Default.Lookup("Pine"));
        var service = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog([]));
        service.RegisterTargets(grid, [new(key, "Pine", [new(0, 0, 0)], descriptorOverride: descriptor)]);
        var first = service.CaptureOwnedProfile(key);
        Assert.Same(first, service.CaptureOwnedProfile(key));
        service.RestoreState([service.CaptureState().Single() with { DamageTaken = 1, LastDamagedTick = 7 }]);
        Assert.Same(first, service.CaptureOwnedProfile(key));
        var damage = TimberbornWildfirePersistenceCodec.CaptureConsequences(service);
        Assert.Equal(new TimberbornBurnDamagePersistenceEntry(key.StableId, 1, 7), damage.BurnDamageStates.Single());
        ((TimberbornBurnDamageResourceStack[])descriptor.ResourceYields)[0] = new("Log", 3);
        var changed = service.CaptureOwnedProfile(key);
        Assert.Equal(2, first.ResourceYields.Single().Amount);
        Assert.Equal(3, changed.ResourceYields.Single().Amount);
        Assert.Same(changed, service.CaptureOwnedProfile(key));
        Assert.True(service.RemoveTarget(key));
        Assert.Throws<KeyNotFoundException>(() => service.CaptureOwnedProfile(key));
        Assert.Empty(TimberbornWildfirePersistenceCodec.CaptureConsequences(service).BurnDamageStates);
        Assert.Equal(1, damage.BurnDamageStates.Single().DamageTaken);
    }
}
