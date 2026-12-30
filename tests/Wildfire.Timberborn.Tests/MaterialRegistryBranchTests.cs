using System.Collections;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class MaterialRegistryBranchTests
{
    private static readonly FireGrid Grid = new(32, 32, 2);
    private static readonly TimberbornMaterialPart Pine = TimberbornMaterialPart.Tree("Pine");

    private static TimberbornMaterialProjection Plant(int id, int cell) =>
        new(new Guid(id, 0, 0, new byte[8]), [new(new(0, 0, 0), cell)], [Pine]);

    [Fact]
    public void PublishedCellsKeepVisibleHiddenAndUnselectedContributorsReadOnly()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        var pile = new TimberbornMaterialProjection(Guid.NewGuid(), [new(new(0, 0, 0), 2)],
            [TimberbornMaterialPart.RecoveredStock()]);
        registry.Reconcile([Plant(1, 0), Plant(2, 1), Plant(3, 1), pile], []);

        for (int cell = 0; cell < 3; cell++)
        {
            var contributors = registry.ResolveCell(cell).Contributors;
            Assert.Same(contributors, ((ICollection)contributors).SyncRoot);
            var list = (IList<TimberbornMaterialContributor>)contributors;
            Assert.Throws<NotSupportedException>(() => list[0] = contributors[0]);
        }
    }

    [Fact]
    public void HarvestPublishesANewGenerationWithoutChangingEarlierSlots()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        var tree = Plant(1, 1);
        registry.Reconcile([tree], []);
        var opening = registry.CaptureBindings();
        var original = Assert.IsType<PublishedSlots>(Assert.Single(opening.Entities).Slots);
        Assert.Same(opening.Entities, ((ICollection)opening.Entities).SyncRoot);
        Assert.Same(original, ((ICollection)original).SyncRoot);
        Assert.False(PublishedSlots.HasNewGeneration(original));

        var stock = new TimberbornMaterialProjection(tree.EntityId, tree.Footprint, [Pine], 1);
        var changed = registry.Rebuild(registry.Baseline, [stock]).CaptureBindings();
        var harvested = Assert.IsType<PublishedSlots>(Assert.Single(changed.Entities).Slots);
        Assert.Same(changed.Entities, ((ICollection)changed.Entities).SyncRoot);
        Assert.True(PublishedSlots.HasNewGeneration(harvested));
        Assert.False(PublishedSlots.HasNewGeneration(original));
        Assert.Single(original);
        Assert.Equal([0u, 1u], harvested.Select(slot => slot.MaterialGeneration));
    }

    [Fact]
    public void RebuildingAfterPublicChangesKeepsInactiveBindingsInTheUnchangedTail()
    {
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        var trees = Enumerable.Range(1, 256).Select(i => Plant(i * 2, i)).ToArray();
        var prior = source.Rebuild(source.Baseline, trees);
        var moved = Plant(4, 500);
        prior.Reconcile([moved], [trees[0].EntityId, trees[^1].EntityId]);
        var saved = prior.CaptureBindings();

        var added = Plant(1, 501);
        var stock = new TimberbornMaterialProjection(moved.EntityId, moved.Footprint, [Pine], 1);
        var next = prior.Rebuild(prior.Baseline, [added, stock, .. trees[2..^1]]);
        var result = next.CaptureBindings();

        Assert.Equal(added.EntityId, result.Entities[0].EntityId);
        Assert.Same(saved.Entities[0], result.Entities[1]);
        Assert.Equal([0u, 1u], result.Entities[2].Slots.Select(slot => slot.MaterialGeneration));
        for (int i = 2; i < saved.Entities.Count; i++)
            Assert.Same(saved.Entities[i], result.Entities[i + 1]);
        Assert.False(next.DesiredCells.ContainsKey(1));
        Assert.False(next.DesiredCells.ContainsKey(2));
        Assert.False(next.DesiredCells.ContainsKey(256));
        Assert.Single(saved.Entities[1].Slots);
        Assert.Equal(moved.EntityId, next.ResolveCell(500).Owner!.Value.EntityId);
    }

    [Fact]
    public void SiblingPlansAndLaterReconciliationKeepIndependentCellsAndBindings()
    {
        var trees = Enumerable.Range(1, 512).Select(i => Plant(i, i)).ToArray();
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        source.Reconcile(trees, []);
        using var reading = source.DesiredCells.GetEnumerator();
        Assert.True(reading.MoveNext());

        // Change several owners sharing the same page, including the high bit.
        var moved = trees.ToArray();
        moved[62] = Plant(63, 700);
        moved[126] = Plant(127, 701);
        moved[190] = Plant(900, 702);
        var first = source.Rebuild(source.Baseline, moved);
        var second = source.Rebuild(source.Baseline, trees.Skip(1).ToArray());
        var restored = first.Rebuild(first.Baseline, trees);
        var before = first.DesiredCells;
        first.Reconcile([Plant(63, 703)], [moved[126].EntityId]);

        Assert.True(first.HasEntityBinding(moved[190].EntityId));
        Assert.True(restored.HasEntityBinding(moved[190].EntityId));
        Assert.False(source.HasEntityBinding(moved[190].EntityId));
        Assert.False(second.HasEntityBinding(moved[190].EntityId));
        Assert.Equal(511, first.DesiredCells.Count);
        Assert.Equal(512, before.Count);
        // The handoff checks walk values, while the field scan walks pairs.
        // Both must see the same cells in each published view.
        foreach (var view in new[] { source.DesiredCells, before, first.DesiredCells, second.DesiredCells })
            Assert.Equal(view.Select(pair => pair.Value), view.Values);
        Assert.False(first.DesiredCells.ContainsKey(701));
        Assert.Equal(moved[126].EntityId, before[701].Owner!.Value.EntityId);
        Assert.Equal(moved[62].EntityId, first.DesiredCells[703].Owner!.Value.EntityId);
        Assert.False(second.DesiredCells.ContainsKey(1));
        Assert.Equal(source.DesiredCells.Keys.Order(), restored.DesiredCells.Keys.Order());

        int inspected = 0;
        do
        {
            var (cell, material) = reading.Current;
            Assert.Equal(trees[cell - 1].EntityId, material.Owner!.Value.EntityId);
            Assert.Equal(material.Owner, restored.ResolveCell(cell).Owner);
            if (cell != 1) Assert.Equal(material.Owner, second.ResolveCell(cell).Owner);
            inspected++;
        } while (reading.MoveNext());
        Assert.Equal(trees.Length, inspected);
    }

    [Fact]
    public void FailureWhileResolvingNewCellsLeavesTheOriginalAvailableForAnotherPlan()
    {
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        var tree = Plant(1, 63);
        source.Reconcile([tree], []);
        var saved = source.CaptureBindings();
        var building = new TimberbornMaterialProjection(Guid.NewGuid(), [new(new(0, 0, 0), 127)],
            [TimberbornMaterialPart.Building("LumberMill.Folktails")]);
        var cargo = new TimberbornMaterialProjection(Guid.NewGuid(), building.Footprint,
            [TimberbornMaterialPart.StoredGood("Log")]);

        Assert.Throws<InvalidOperationException>(() => source.Rebuild(source.Baseline, [building, cargo]));
        Assert.False(source.HasEntityBinding(cargo.EntityId));
        Assert.False(source.HasEntityBinding(building.EntityId));
        Assert.Same(saved, source.CaptureBindings());
        Assert.Equal(tree.EntityId, source.ResolveCell(63).Owner!.Value.EntityId);
        var retry = source.Rebuild(source.Baseline, [building]);
        Assert.Equal(saved.NextTargetId, retry.TargetIdFor(building.EntityId));
        Assert.Null(retry.ResolveCell(63).Owner);
    }
}
