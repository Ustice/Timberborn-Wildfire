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

    [Fact]
    public void RefreshesPreserveOlderAndSiblingReadingsAcrossPageBoundaries()
    {
        var original = PineStand(259);
        var slots = new[] { 0, 126, 127, 128, 129, 255, 256, 258 };
        var changes = slots.Select(i => DisableTree(original, i)).ToArray();
        var next = original.RefreshBodies(changes)!;
        var sibling = original.RefreshBodies([changes[^1]])!;
        var later = next.RefreshBodies([DisableTree(next, 130)])!;

        Assert.Null(original.RefreshBodies([changes[0], changes[2], changes[1]]));
        Assert.Null(next.RefreshBodies([changes[0], changes[1], changes[1]]));
        Assert.True(next.TryGetRefresh(original, out var edited));
        Assert.Equal(slots, edited.ToArray());
        Assert.False(later.TryGetRefresh(original, out _));
        Assert.False(next.TryGetRefresh(sibling, out _));
        Assert.Equal(original.Bodies.Select(b => b.EntityId), next.Bodies.Select(b => b.EntityId));
        for (int i = 0; i < original.Bodies.Count; i++)
        {
            Assert.True(original.Bodies[i].Yields.Single().YieldEnabled);
            Assert.Equal(!slots.Contains(i), next.Bodies[i].Yields.Single().YieldEnabled);
            Assert.Equal(i != slots[^1], sibling.Bodies[i].Yields.Single().YieldEnabled);
            Assert.Equal(i != 130 && !slots.Contains(i), later.Bodies[i].Yields.Single().YieldEnabled);
            if (!slots.Contains(i)) Assert.Same(original.Bodies[i], next.Bodies[i]);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => next.Bodies[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => next.Bodies[next.Bodies.Count]);
    }

    [Fact]
    public void SparseRefreshDoesNotCopyEveryOwnerReference()
    {
        const int count = 4146;
        var world = PineStand(count);
        var patch = new[] { DisableTree(world, count / 2) };
        var restore = new[] { patch[0] with { Body = world.Bodies[count / 2] } };
        var current = world.RefreshBodies(patch)!.RefreshBodies(restore)!;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4; i++)
            current = current.RefreshBodies(patch)!.RefreshBodies(restore)!;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.True(bytes < count * IntPtr.Size, $"Eight single-owner refreshes allocated {bytes} bytes");
        Assert.True(world.SameReadings(current));
    }

    [Fact]
    public void ComparingOneChangedTreeDoesNotAllocatePerUnchangedOwner()
    {
        const int count = 4146;
        var original = PineStand(count);
        var refreshed = original.RefreshBodies([DisableTree(original, count / 2)])!;
        var previous = new TimberbornOwnedRestoreObservation(original, (_, roles) =>
            new(roles, null, false, true, .5f, false, false, false));
        var current = new TimberbornOwnedRestoreObservation(refreshed, (_, roles) =>
            new(roles, null, false, true, .5f, false, false, false));

        Assert.Equal(MaterialLayoutChange.None, previous.CompareLayout(current, new()));
        long start = GC.GetAllocatedBytesForCurrentThread();
        var change = previous.CompareLayout(current, new());
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(MaterialLayoutChange.None, change);
        Assert.True(bytes < count * IntPtr.Size, $"One refreshed tree allocated {bytes} bytes during comparison");
    }

    private static TimberbornInitialWorldCapture PineStand(int count)
    {
        var grid = new FireGrid(count, 1, 2);
        var trees = Enumerable.Range(0, count).Select(i => Tree(new Guid(i + 1, 0, 0, new byte[8]), i)).ToArray();
        return new(grid, trees, [], [], new(grid, [], [], []),
            new(trees.Select(tree => new TimberbornBodyInventoryDeclarations(tree.EntityId, []))));
    }

    private static TimberbornInitialWorldCapture.BodyRefresh DisableTree(TimberbornInitialWorldCapture world, int i) =>
        new(i, Tree(world.Bodies[i].EntityId, i, enabled: false), world.InventoryDeclarations!.Bodies[i]);
}
