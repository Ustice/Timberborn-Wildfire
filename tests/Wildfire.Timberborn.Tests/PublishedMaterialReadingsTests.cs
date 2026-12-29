using System.Collections;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Fact]
    public void PublishedYieldAndStockCannotDivergeFromTheirCapturedFuelFacts()
    {
        var tree = Tree(A, 3);
        var tank = new TimberbornInventoryMaterial(new(TimberbornNativeInventoryRole.Stockpile, "Inventory"),
            true, [new("Log", 7)]);
        var warehouse = new TimberbornInitialMaterialBody(B, "SmallWarehouse.IronTeeth", TimberbornInitialBodyShape.Stockpile,
            [new(new(0, 0, 0), 4)], [], [tank], [new("Log", 3)]);

        AssertProtected(tree.Yields);
        AssertProtected(warehouse.ConstructionResources!);
        AssertProtected(warehouse.Inventories);
        AssertProtected(tank.Stock);
        AssertProtected(tank.Goods);
        AssertProtected(warehouse.CompositionGaps);
    }

    [Fact]
    public void PublishedLifecycleAndDeclarationsKeepTheirVerifiedOwnerOrder()
    {
        var restored = ObserveBodies([Tree(A, 3), Tree(B, 4)], excluded: [new(C, "Pine", TimberbornInitialCaptureExclusion.Deleted)]);
        var world = restored.CurrentWorld;
        var live = new TimberbornOwnedRestoreObservation(world, (_, roles) =>
            new(roles, null, false, true, null, false, false, false));

        AssertProtected(world.Excluded);
        AssertProtected(world.WaterSources);
        AssertProtected(restored.RetainedBodies);
        AssertProtected(restored.States);
        AssertProtected(live.States);
        AssertProtected(live.InventoryDeclarations.Bodies);
        Assert.Same(live.InventoryDeclarations.Bodies[0].Declarations, live.States[0].Inventories);
    }

    [Fact]
    public void PublishedInventoryRolesRetainTheCheckedCopyAndRejectAmbiguousNames()
    {
        TimberbornInventoryDeclaration first = new(TimberbornNativeInventoryRole.Stockpile, "Stock");
        TimberbornInventoryDeclaration next = new(TimberbornNativeInventoryRole.SimpleOutput, "Output");
        TimberbornInventoryDeclaration[] input = [next, first];
        var roles = new TimberbornBodyInventoryDeclarations(A, input);
        Assert.Equal([next, first], input);
        input[1] = next;
        Assert.Equal([first, next], roles.Declarations);
        AssertProtected(roles.Declarations);
        Assert.Throws<ArgumentException>(() => new TimberbornBodyInventoryDeclarations(A, input));
        Assert.Throws<ArgumentException>(() => new TimberbornBodyInventoryDeclarations(A, [null!]));
        Assert.Throws<ArgumentException>(() => new TimberbornBodyInventoryDeclarations(A, [first, new(next.Role, first.ComponentName)]));
    }

    private static void AssertProtected<T>(IReadOnlyList<T> list)
    {
        Assert.Same(list, ((ICollection)list).SyncRoot);
        Assert.Throws<NotSupportedException>(() => ((IList<T>)list).Clear());
    }
}
