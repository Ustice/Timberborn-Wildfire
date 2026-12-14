using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedAccountingCaptureTests
{
    [Fact]
    public void RepeatedCropNamesKeepIndependentDamageLocationsAndDifferentAccountingYields()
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
        var damage = new TimberbornConsequencePersistenceSnapshot([new(owners[0].TargetKey.StableId, 1, 7)]);
        var restored = TimberbornBurnDamageService.CreateFromSavedOwnedDefinitions(grid, history, damage, facts.Reverse().ToArray());
        for (int i = 0; i < owners.Length; i++)
        {
            var state = restored.States[owners[i].TargetKey];
            Assert.Equal(amounts[i] * 3, state.DamageCapacity);
            Assert.Equal(3 - i, Assert.Single(state.OwnedCellIndices));
            Assert.Equal(i == 0 ? 1 : 0, state.DamageTaken);
            Assert.Equal(owners[i].TargetKey, restored.TargetKeyByCellIndex[3 - i]);
        }
        Assert.NotSame(restored.States[owners[0].TargetKey].AccountedResourceIds,
            restored.States[owners[1].TargetKey].AccountedResourceIds);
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
        Assert.Same(first.States[key], clean.States[key]);
        Assert.NotSame(first.States[key], injured.States[key]);
        Assert.Equal(4, injured.States[key].DamageTaken);
        Assert.Equal(9u, injured.States[key].LastDamagedTick);
        Assert.Equal(0, first.States[key].DamageTaken);

        var moved = new TimberbornInitialMaterialBody(id, body.SpecId, body.Shape,
            [new(new(0, 0, 0), 1)], body.Yields, body.Inventories, null);
        var next = Stage(moved, 4, injured);
        Assert.Equal(1, Assert.Single(next.States[key].OwnedCellIndices));
        Assert.Equal(0, Assert.Single(injured.States[key].OwnedCellIndices));
        Assert.Equal(4, next.States[key].DamageTaken);
        Assert.Throws<ArgumentException>(() => Stage(OwnedNativeRestoreFixture.Facts(5, declared: 6), 4, injured));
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
