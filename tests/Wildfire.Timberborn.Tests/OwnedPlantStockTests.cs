using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornInitialMaterialBody PlantWithStock(bool tree, int amount)
    {
        var declaration = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.GoodStack, "GoodStack");
        string good = tree ? "Log" : "Carrot";
        var role = tree ? TimberbornCapturedYieldRole.Cuttable : TimberbornCapturedYieldRole.Gatherable;
        return new(A, tree ? "Pine" : "Carrot", tree ? TimberbornInitialBodyShape.Tree : TimberbornInitialBodyShape.Crop,
            [new(new(0, 0, 0), 3)], [new(role, role.ToString(), good, 2, good, 2, false, true)],
            [new(declaration, true, [new(good, amount)])], null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GatheringChangesOnlyThePlantWithStockAndCannotRefillItsFuel(bool tree)
    {
        TimberbornInitialMaterialBody[] At(int amount) => [PlantWithStock(tree, amount), Tree(B, 4)];
        using var f = new Fixture(At(2));
        f.LifecycleStep();
        var first = f.Session.Registry;
        f.Current = ObserveBodies(At(1));
        f.LifecycleStep();
        Assert.Same(first, f.Session.Registry);
        var before = f.Save().OwnedMaterial!.CaptureSimulation();
        foreach (int stock in new[] { 0, 2 })
        {
            f.Current = ObserveBodies(At(stock));
            f.LifecycleStep();
            AssertLifecycleProfile("refreshed_plants=1", f.Session.LastLifecycleProfile);
            Assert.Same(first.CaptureBindings(), f.Session.Registry.CaptureBindings());
            Assert.Same(first.ResolveCell(4), f.Session.Registry.ResolveCell(4));
            var saved = f.Save();
            var current = saved.OwnedMaterial!.CaptureSimulation();
            Assert.Equal(PackedCell.Fuel(before.Cells[3]), PackedCell.Fuel(current.Cells[3]));
            Assert.Equal(before.TargetIds[3], current.TargetIds[3]);
            f.AssertCompleteRestore(saved);
        }
    }

    [Fact]
    public void DormantHarvestStackStillRequiresTheOriginalDeclaration()
    {
        using var f = new Fixture([PlantWithStock(true, 2)]);
        f.LifecycleStep();
        var bound = f.Session.Registry.CaptureBindings();
        var world = f.Current.CurrentWorld;
        var dormant = new TimberbornInitialWorldCapture(Grid, [Tree(A, 3)], [], [], world.Environment, world.InventoryDeclarations!);
        f.Current = new(dormant, (body, roles) => new(roles, null, false, true, null, false, false, false));
        f.LifecycleStep();
        Assert.Same(bound, f.Session.Registry.CaptureBindings());
        AssertLifecycleProfile("refreshed_plants=1", f.Session.LastLifecycleProfile);
        f.AssertCompleteRestore(f.Save());
        f.Current = ObserveBodies([Tree(A, 3)]);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Equal(2, f.Session.Simulator.Simulations);
    }

    [Fact]
    public void LatePlantQuantityChangeRejectsTheWholePlan()
    {
        using var f = new Fixture([PlantWithStock(true, 1)]);
        f.LifecycleStep();
        var registry = f.Session.Registry;
        f.AfterCapture = () => f.Current = ObserveBodies([PlantWithStock(true, 2)]);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Same(registry, f.Session.Registry);
        Assert.Equal(1, f.Session.Simulator.Simulations);
    }
}
