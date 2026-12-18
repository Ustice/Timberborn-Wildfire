using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Fact]
    public void ARefreshIsRelativeOnlyToItsImmediateBodyCapture()
    {
        var original = ObserveBodies([Tree(A, 3), Warehouse(7)]).CurrentWorld;
        var roles = original.InventoryDeclarations!.Bodies;
        var patch = new[] { new TimberbornInitialWorldCapture.BodyRefresh(1, Warehouse(2, "Plank"), roles[1]) };
        var next = original.RefreshBodies(patch)!.WithEnvironment(original.Environment);
        patch[0] = new(0, Tree(A, 3, enabled: false), roles[0]);
        var later = next.RefreshBodies(patch)!;
        var sibling = original.RefreshBodies(patch)!;
        Assert.True(next.TryGetRefresh(original.WithEnvironment(next.Environment), out var slots));
        Assert.Equal([1], slots.ToArray());
        Assert.True(later.TryGetRefresh(next, out slots));
        Assert.Equal([0], slots.ToArray());
        Assert.False(later.TryGetRefresh(original, out _));
        Assert.False(later.TryGetRefresh(sibling, out _));
        Assert.False(next.TryGetRefresh(later, out _));
        Assert.False(next.SameReadings(original));

        foreach (var prior in new[] { original, sibling })
        {
            var updates = new MaterialLayoutUpdates();
            Assert.Equal(MaterialLayoutChange.None, prior.CompareLayout(later, updates));
            Assert.Same(next.Bodies[1], Assert.Single(updates.MaterialChanges));
        }
        Assert.Equal(MaterialLayoutChange.MaterialContents, original.CompareLayout(next));
        Assert.Equal(MaterialLayoutChange.MaterialContents, next.CompareLayout(original));
        var quantities = next.RefreshBodies([new(1, Warehouse(4, "Plank"), roles[1])])!;
        Assert.Equal(MaterialLayoutChange.None, next.CompareLayout(quantities));
        Assert.False(next.SameReadings(quantities));
    }

    [Fact]
    public void RefreshingStockCannotHideAnUnrelatedUnsupportedDeath()
    {
        var initial = ObserveBodies([Tree(A, 3), Warehouse(7)]).CurrentWorld;
        var next = initial.RefreshBodies([new(1, Warehouse(1), initial.InventoryDeclarations!.Bodies[1])])!;
        static TimberbornOwnedRestoreObservation Read(TimberbornInitialWorldCapture world, bool dead) =>
            new(world, (body, roles) => body.EntityId == A
                ? new(roles, null, dead, !dead, .8f, false, false, false)
                : new(roles, null, null, false, null, false, false, false));
        var previous = Read(initial, false);
        previous.RequireSupportedCurrentWorld();
        var current = Read(next, true);
        Assert.Equal(MaterialLayoutChange.None, previous.CompareLayout(current, new()));
        Assert.Throws<NotSupportedException>(() => current.RequireSupportedCurrentWorld(previous));
    }
}
