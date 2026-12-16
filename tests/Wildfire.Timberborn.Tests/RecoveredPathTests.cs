using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornInitialMaterialBody DroppedLogs(Guid id) => new(id, "RecoveredGoodStack",
        TimberbornInitialBodyShape.RecoveredGoodStack, [new(new(0, 0, 0), 5)], [],
        [new(new(TimberbornNativeInventoryRole.RecoveredGoodStack, "GoodStack"), true, [new("Log", 3), new("ScrapMetal", 20)])], null);

    private static TimberbornInitialMaterialBody ScrapOnly(Guid id) => new(id, "RecoveredGoodStack",
        TimberbornInitialBodyShape.RecoveredGoodStack, [new(new(0, 0, 0), 5)], [],
        [new(new(TimberbornNativeInventoryRole.RecoveredGoodStack, "GoodStack"), true, [new("ScrapMetal", 13)])], null);

    [Fact]
    public void PartialPilePickupKeepsThePlanButStillChangesTheExactNativeReading()
    {
        var original = DroppedLogs(A);
        var partial = new TimberbornInitialMaterialBody(A, original.SpecId, original.Shape,
            original.Footprint, [], [new(original.Inventories[0].Declaration, true,
                [new("Log", 1), new("ScrapMetal", 17)])], null);
        Assert.False(original.SameReadings(partial));
        using var f = new Fixture([original]);
        Assert.NotNull(f.LifecycleStep());
        var registry = f.Session.Registry;
        var damage = f.Session.Damage;
        f.Current = ObserveBodies([partial]);
        Assert.NotNull(f.LifecycleStep());
        Assert.Same(registry, f.Session.Registry);
        Assert.Same(damage, f.Session.Damage);
        AssertLifecycleProfile("layout_reused=True", f.Session.LastLifecycleProfile);
        f.AssertCompleteRestore(f.Save());
    }

    [Fact]
    public void HaulingTheLastLogOnBareGroundArchivesRemainingFuelWithoutRefillingOnReturn()
    {
        var pile = DroppedLogs(A);
        using var f = new Fixture([pile]);
        f.Session.Simulator.RegisterChange(new(5, SetFuel: 1));
        Assert.NotNull(f.LifecycleStep());
        Assert.Equal(1, PackedCell.Fuel(f.Save().OwnedMaterial!.CaptureSimulation().Cells[5]));

        var damage = f.Session.Damage;
        f.Current = ObserveBodies([ScrapOnly(A)]);
        Assert.NotNull(f.LifecycleStep());
        Assert.Same(damage, f.Session.Damage);
        AssertLifecycleProfile("refreshed_piles=1 ", f.Session.LastLifecycleProfile);
        var cleared = f.Save();
        Assert.Equal(0, PackedCell.Fuel(cleared.OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.Null(f.Session.Registry.ResolveCell(5).Owner);
        Assert.Null(f.Session.Registry.ResolveCell(5).IdentityFor(null));
        Assert.Single(f.Session.Registry.ResolveCell(5).Contributors);
        f.AssertCompleteRestore(cleared);

        f.Current = ObserveBodies([pile]);
        Assert.NotNull(f.LifecycleStep());
        var returned = f.Save();
        Assert.Equal(A, f.Session.Registry.ResolveCell(5).Owner!.Value.EntityId);
        Assert.Equal(1, PackedCell.Fuel(returned.OwnedMaterial!.CaptureSimulation().Cells[5]));
        f.AssertCompleteRestore(returned);
    }

    [Theory]
    [InlineData(false, "Path")]
    [InlineData(true, "Path")]
    [InlineData(false, "Path(Clone)")]
    [InlineData(true, "Path(Clone)")]
    public void RecoveredLogsOnAPathKeepTheirOwnTargetThroughReloadAndHauling(bool pathFirst, string pathName)
    {
        Guid pathId = pathFirst ? A : B;
        Guid pileId = pathFirst ? B : A;
        var path = new TimberbornInitialMaterialBody(pathId, pathName, TimberbornInitialBodyShape.Structure,
            [new(new(0, 0, 0), 5)], [], [new(new(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite"), false, [])], []);
        using var f = new Fixture([path, DroppedLogs(pileId)]);
        Assert.NotNull(f.LifecycleStep());
        var cell = f.Session.Registry.ResolveCell(5);
        Assert.Equal(pileId, cell.Owner!.Value.EntityId);
        Assert.Null(cell.IdentityFor(pathId));
        var pileSlot = Assert.IsType<FireSimMaterialIdentity>(cell.IdentityFor(pileId));
        Assert.Equal(pileSlot, cell.IdentityFor(null));
        Assert.False(cell.HasSameEntityStorageComposite);
        Assert.Equal(2, cell.Contributors.Count);
        var before = f.Save();
        Assert.Equal(TimberbornResourceFuelCatalog.Default.Lookup("Log").FuelValue,
            PackedCell.Fuel(before.OwnedMaterial!.CaptureSimulation().Cells[5]));
        f.AssertCompleteRestore(before);

        var scrap = ScrapOnly(pileId);
        f.Current = ObserveBodies([path, scrap]);
        Assert.NotNull(f.LifecycleStep());
        var cleared = f.Save();
        var revealed = f.Session.Registry.ResolveCell(5);
        Assert.Equal(pathId, revealed.Owner!.Value.EntityId);
        Assert.Null(revealed.IdentityFor(pileId));
        var pathSlot = Assert.IsType<FireSimMaterialIdentity>(revealed.IdentityFor(pathId));
        var step = new FireSimStepCoordinator(cleared.OwnedMaterial!.CaptureSimulation(), 1);
        Assert.True(step.OwnsSettledCell(5, pathSlot));
        Assert.False(step.OwnsSettledCell(5, pileSlot));
        Assert.Equal(2, revealed.Contributors.Count);
        Assert.Equal(0, PackedCell.Fuel(cleared.OwnedMaterial!.CaptureSimulation().Cells[5]));
        f.AssertCompleteRestore(cleared);

        f.Native.Live.Remove(pileId);
        f.Current = ObserveBodies([path]);
        Assert.NotNull(f.LifecycleStep());
        Assert.Equal(pathId, f.Session.Registry.ResolveCell(5).Owner!.Value.EntityId);
        var after = f.Save();
        Assert.Equal(0, PackedCell.Fuel(after.OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner,
            after.OwnedMaterial.History!.Owners.Single(owner => owner.EntityId == pileId).Retention);
        f.AssertCompleteRestore(after);
    }

    [Fact]
    public void PlatformHidesIndependentStockWithoutTakingItsFuelOrItsIdentity()
    {
        var platform = new TimberbornInitialMaterialBody(A, "Platform.IronTeeth(Clone)",
            TimberbornInitialBodyShape.Structure, [new(new(0, 0, 0), 5)], [], [], [new("Log", 2)]);
        var pile = DroppedLogs(B);
        using var f = new Fixture([platform, pile]);
        Assert.NotNull(f.LifecycleStep());
        var cell = f.Session.Registry.ResolveCell(5);
        Assert.Equal(A, cell.Owner!.Value.EntityId);
        Assert.Equal(2, cell.Contributors.Count);
        Assert.False(cell.HasSameEntityStorageComposite);
        Assert.Equal(platform.BodyProfile.FuelValue, PackedCell.Fuel(cell.PackedDefinition));
        f.AssertCompleteRestore(f.Save());

        f.Native.Live.Remove(A);
        f.Current = ObserveBodies([pile]);
        Assert.NotNull(f.LifecycleStep());
        var revealed = f.Session.Registry.ResolveCell(5);
        Assert.Equal(B, revealed.Owner!.Value.EntityId);
        var saved = f.Save();
        Assert.Equal(TimberbornResourceFuelCatalog.Default.Lookup("Log").FuelValue,
            PackedCell.Fuel(saved.OwnedMaterial!.CaptureSimulation().Cells[5]));
        f.AssertCompleteRestore(saved);
    }
}
