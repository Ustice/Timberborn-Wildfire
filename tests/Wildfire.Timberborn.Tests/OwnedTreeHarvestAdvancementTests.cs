using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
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
        [new(HarvestInventory, true, stock > 0 ? [new("Log", stock)] : [])], null);

    private static TimberbornOwnedRestoreObservation HarvestObservation(int stock)
    {
        var body = HarvestTree(true, stock); var current = ObserveBodies([body]);
        return new(current.CurrentWorld, [body], [new(A, TimberbornInitialCaptureExclusion.TreeLeftover, true, true,
            [HarvestInventory], supportsEmptyTreeRemnant: stock == 0, supportsHarvestedTreeStock: true)]);
    }
}
