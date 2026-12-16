using System.Text.Json;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeMaterialRegistryTests
{
    private static readonly FireGrid Grid = new(12, 12, 4);
    private static readonly Guid TreeId = Guid.Parse("00000000-0000-0000-0000-000000000011");
    private static readonly Guid BuildingId = Guid.Parse("00000000-0000-0000-0000-000000000022");

    [Theory]
    [InlineData(1u)]
    [InlineData(uint.MaxValue - 1)]
    public void SparseRestoresKeepHolesAndExactGenerationsWithoutAllocatingToTheCursor(uint target)
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.RestoreBindings(new(2, target + 1,
            [new(TreeId, target, uint.MaxValue,
                [new(new(0, 0, 0), 3), new(new(0, 0, 0), uint.MaxValue - 1, 1)])]));
        Assert.True(registry.TryResolveOrigin(target, out var origin));
        Assert.Equal(TreeId, origin);
        Assert.False(registry.TryResolveOrigin(target + 1, out _));
        Assert.False(registry.IsSlotBound(target, 1));
        Assert.False(registry.IsSlotBound(target, 2));
        Assert.False(registry.IsSlotBound(target, 4));
        Assert.Equal(0u, registry.GetMaterialGeneration(target, 3));
        Assert.Equal(1u, registry.GetMaterialGeneration(target, uint.MaxValue - 1));
        Assert.Equal(2, registry.CaptureBindings().Version);
        Assert.Throws<ArgumentException>(() => registry.GetMaterialGeneration(target, uint.MaxValue));
    }

    [Fact]
    public void PlantingAcrossPageBoundariesKeepsOldAndHiddenOriginsIndependent()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var tree = TimberbornMaterialPart.Tree("Pine");
        var plants = Enumerable.Range(1, 260).Select(i =>
            Project(new Guid(i, 0, 0, new byte[8]), i, tree)).ToArray();
        original.Reconcile(plants.Take(127), []);
        var previous = original.CaptureBindings();
        var next = original.Rebuild(new(Grid, []), plants.Skip(1).ToArray());
        Assert.Same(previous, original.CaptureBindings());
        foreach (var (plant, i) in plants.Select((p, i) => (p, i)))
        {
            uint target = (uint)i + 1;
            Assert.Equal(i < 127, original.TryResolveOrigin(target, out _));
            Assert.True(next.TryResolveOrigin(target, out var id));
            Assert.Equal(plant.EntityId, id);
            Assert.Equal(0u, next.GetMaterialGeneration(target, 1));
            Assert.False(next.IsSlotBound(target, 0));
            Assert.False(next.IsSlotBound(target, 2));
        }
        Assert.False(next.TryResolveOrigin(261, out _));
        Assert.False(next.TryResolveOrigin(0, out _));
        Assert.False(next.TryResolveOrigin(uint.MaxValue, out _));
        Assert.False(next.IsSlotBound(uint.MaxValue, 1));
    }

    [Fact]
    public void RebuildReplacesActiveProjectionsWithoutChangingTheSourceOrItsHiddenSlots()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var pine = Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"));
        var building = Project(BuildingId, 10, TimberbornMaterialPart.Building("SmallWarehouse.IronTeeth"));
        original.Reconcile([pine, building], []);
        var saved = original.CaptureBindings();
        var hidden = original.ResolveCell(10).Contributors.Single(c => c.Owner.EntityId == TreeId).Owner;
        var removed = original.ResolveCell(10).Owner!.Value;
        var baseline = new TimberbornMaterialBaseline(Grid, [new(10, FireSimBaselineDefinition.Water)]);
        var rebuilt = original.Rebuild(baseline, [pine]);

        Assert.Equal(hidden, rebuilt.ResolveCell(10).Owner);
        Assert.True(rebuilt.IsSlotBound(removed.TargetId, removed.SlotId));
        Assert.Equal(removed, original.ResolveCell(10).Owner);
        var moved = new TimberbornMaterialProjection(TreeId, [Slot(0, 11), Slot(1, 12)], pine.Parts);
        rebuilt.Reconcile([moved], []);
        Assert.Equal(hidden, rebuilt.ResolveCell(11).Owner);
        Assert.Equal(FireSimBaselineDefinition.Water.PackedMaterial, (uint)rebuilt.ResolveCell(10).PackedDefinition);
        Assert.True(rebuilt.IsSlotBound(hidden.TargetId, 2));
        Assert.False(original.IsSlotBound(hidden.TargetId, 2));
        Assert.Same(saved, original.CaptureBindings());
        original.Reconcile([], [BuildingId]);
        Assert.Equal(hidden, original.ResolveCell(10).Owner);
        Assert.Null(original.ResolveCell(11).Owner);
    }

    [Fact]
    public void APartialCopyCanFollowUnchangedOwnersIntoANewBaselineWithoutPublishingItEarly()
    {
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        var tree = Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"));
        source.Reconcile([tree], []);
        Assert.Equal(1, source.PrepareCopy(1));
        var environment = new TimberbornInitialEnvironmentCapture(Grid, [], [], [new(10, 0, 0, 4, .2f, 0, 0)]);
        var flooded = source.WithUpdates(new() { RefreshBaseline = true }, environment);

        Assert.Equal(0, source.PreparedRows);
        Assert.Equal(1, flooded.PreparedRows);
        Assert.Equal(TreeId, flooded.ResolveCell(10).Owner!.Value.EntityId);
        Assert.Equal(1, flooded.PrepareCopy(1));
        var cut = flooded.Rebuild(flooded.Baseline, []);
        Assert.Equal(WildfireMaterialClass.Water, cut.ResolveCell(10).Profile.MaterialClass);
        Assert.Equal(TreeId, source.ResolveCell(10).Owner!.Value.EntityId);
        Assert.Equal(TreeId, flooded.ResolveCell(10).Owner!.Value.EntityId);
        Assert.Equal(WildfireMaterialClass.Empty, source.Rebuild(source.Baseline, []).ResolveCell(10).Profile.MaterialClass);
    }

    [Fact]
    public void EmptyRecoveredPileExposesTheCurrentWaterDuringBothKindsOfRefresh()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var scrap = Project(TreeId, 10, TimberbornMaterialPart.RecoveredStock());
        original.Reconcile([scrap], []);
        var environment = new TimberbornInitialEnvironmentCapture(Grid, [], [], [new(10, 0, 0, 4, .2f, .7f, 0)]);
        var wet = original.WithUpdates(new() { RefreshBaseline = true }, environment);
        var rebuilt = original.Rebuild(TimberbornMaterialBaseline.FromEnvironment(environment), [scrap]);
        foreach (var registry in new[] { wet, rebuilt })
        {
            var exposed = registry.ResolveCell(10);
            Assert.Null(exposed.Owner);
            Assert.Single(exposed.Contributors);
            Assert.Equal(WildfireMaterialClass.Badwater, exposed.Profile.MaterialClass);
            Assert.Equal(FireSimBaselineDefinition.Badwater.PackedMaterial, (uint)exposed.PackedDefinition);
        }
        Assert.Equal(WildfireMaterialClass.Empty, original.ResolveCell(10).Profile.MaterialClass);
    }

    [Fact]
    public void MovingAnOverhangRechecksBothFootprintsButKeepsAnUntouchedTree()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var trees = new TimberbornMaterialProjection(TreeId, [Slot(0, 1), Slot(1, 2), Slot(2, 3)],
            [TimberbornMaterialPart.Tree("Pine")]);
        var warehouse = TimberbornMaterialPart.Building("SmallWarehouse.IronTeeth");
        original.Reconcile([trees, Project(BuildingId, 1, warehouse)], []);
        var bindings = original.CaptureBindings();
        var moved = original.Rebuild(new(Grid, []), [Project(BuildingId, 2, warehouse), trees]);
        Assert.Same(bindings, moved.CaptureBindings());
        Assert.Same(original.ResolveCell(3), moved.ResolveCell(3));
        Assert.Single(moved.ResolveCell(1).Contributors);
        Assert.Equal(TreeId, moved.ResolveCell(1).Owner!.Value.EntityId);
        Assert.Equal(2, moved.ResolveCell(2).Contributors.Count);
        Assert.Equal(original.ResolveCell(1).Owner, moved.ResolveCell(2).Owner);
        var grown = new TimberbornMaterialProjection(BuildingId, [Slot(0, 2), Slot(1, 3)], [warehouse]);
        var enlarged = moved.Rebuild(new(Grid, []), [grown, trees]);
        Assert.NotSame(bindings, enlarged.CaptureBindings());
        Assert.Equal(2u, enlarged.ResolveCell(3).Owner!.Value.SlotId);
        Assert.Equal(BuildingId, enlarged.ResolveCell(3).Owner!.Value.EntityId);
        Assert.True(enlarged.IsSlotBound(enlarged.TargetIdFor(BuildingId), 2));
        Assert.False(moved.IsSlotBound(moved.TargetIdFor(BuildingId), 2));
        Assert.Equal(TreeId, moved.ResolveCell(3).Owner!.Value.EntityId);
    }

    [Fact]
    public void AddedSlotsOnlyReplaceTheirOwnBindingsEvenAcrossGenerationsAndSortedInsertions()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var pine = TimberbornMaterialPart.Tree("Pine");
        var tree = Project(TreeId, 10, pine);
        var hidden = Project(BuildingId, 12, TimberbornMaterialPart.Building("SmallWarehouse.IronTeeth"));
        original.Reconcile([tree, hidden], []);
        var first = original.CaptureBindings();
        var before = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var between = Guid.Parse("00000000-0000-0000-0000-000000000017");
        var after = Guid.Parse("00000000-0000-0000-0000-000000000033");
        var harvest = new TimberbornMaterialProjection(TreeId, [Slot(0, 10)], [pine], 1);
        TimberbornMaterialProjection[] active =
            [Project(after, 16, pine), harvest, Project(between, 14, pine), Project(before, 13, pine)];
        var rebuilt = original.Rebuild(new(Grid, []), active);
        var second = rebuilt.CaptureBindings();

        Assert.Equal(new[] { before, TreeId, between, BuildingId, after }, second.Entities.Select(e => e.EntityId));
        Assert.Same(first.Entities[1], second.Entities[3]);
        Assert.NotSame(first.Entities[0], second.Entities[1]);
        Assert.Equal(1, first.Version);
        Assert.Single(first.Entities[0].Slots);
        Assert.Equal(2, second.Version);
        Assert.Equal(new uint[] { 0, 1 }, second.Entities[1].Slots.Select(s => s.MaterialGeneration));
        Assert.Equal(3u, second.Entities[1].NextSlotId);
        Assert.Equal(6u, second.NextTargetId);
        Assert.Null(rebuilt.ResolveCell(12).Owner);

        var independent = new TimberbornNativeMaterialRegistry(Grid, []);
        independent.RestoreBindings(first);
        independent.Reconcile(active, []);
        Assert.Equal(JsonSerializer.Serialize(independent.CaptureBindings()), JsonSerializer.Serialize(second));
        var restored = rebuilt.Rebuild(new(Grid, []), [tree, hidden]);
        Assert.Same(second, restored.CaptureBindings());
        Assert.Equal(original.ResolveCell(12).Owner, restored.ResolveCell(12).Owner);
        Assert.Equal(1u, restored.GetMaterialGeneration(second.Entities[1].TargetId, 2));
        Assert.Same(first, original.CaptureBindings());
    }

    [Fact]
    public void OneRebuildCanSwapOverhangsAndRetireOneOfSeveralHiddenContributors()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var building = TimberbornMaterialPart.Building("SmallWarehouse.IronTeeth");
        var pine = Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"));
        var pile = Project(Guid.NewGuid(), 10, TimberbornMaterialPart.RecoveredStock());
        var second = Guid.NewGuid();
        original.Reconcile([pine, pile, Project(BuildingId, 10, building), Project(second, 11, building)], []);
        var prior = original.ResolveCell(10);
        var hidden = prior.Contributors.Single(c => c.Owner.EntityId == TreeId);
        var swapped = original.Rebuild(original.Baseline,
            [Project(second, 10, building), Project(BuildingId, 11, building), pine]);

        Assert.Equal(second, swapped.ResolveCell(10).Owner!.Value.EntityId);
        Assert.Equal(BuildingId, swapped.ResolveCell(11).Owner!.Value.EntityId);
        Assert.Equal(2, swapped.ResolveCell(10).Contributors.Count);
        Assert.Same(hidden, swapped.ResolveCell(10).Contributors.Single(c => c.Owner.EntityId == TreeId));
        Assert.Single(swapped.ResolveCell(11).Contributors);
        Assert.Equal(3, prior.Contributors.Count);
        var exposed = swapped.Rebuild(original.Baseline, [pine]);
        Assert.Equal(hidden.Owner, exposed.ResolveCell(10).Owner);
        Assert.False(exposed.DesiredCells.ContainsKey(11));
    }

    [Fact]
    public void IncrementalRegistryMatchesFreshRestoreAcrossHarvestMovementAndRetirement()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var ids = Enumerable.Range(1, 16).Select(i => new Guid(i, 0, 0, new byte[8])).ToArray();
        var active = new Dictionary<Guid, TimberbornMaterialProjection>();
        var random = new Random(809);
        for (int step = 0; step < 120; step++)
        {
            var id = ids[random.Next(ids.Length)];
            if (step % 4 == 0) active.Remove(id);
            else
            {
                int cell = random.Next(1, 20);
                var part = step % 5 == 0 ? TimberbornMaterialPart.RecoveredStock() : TimberbornMaterialPart.Tree("Pine");
                active[id] = new(id, step % 3 == 0 ? [Slot(0, cell), Slot(1, cell + 1)] : [Slot(0, cell)],
                    [part], (uint)(step % 2));
            }
            var baseline = new TimberbornMaterialBaseline(Grid, [new(step % 20 + 1, FireSimBaselineDefinition.Water)]);
            var full = new TimberbornNativeMaterialRegistry(baseline);
            full.RestoreBindings(original.CaptureBindings());
            full.Reconcile(active.Values, []);
            for (int j = 0; j < step % 12; j++) original.PrepareCopy(3);
            var staged = original.Rebuild(baseline, active.Values.Reverse().ToArray());
            Assert.Equal(JsonSerializer.Serialize(full.CaptureBindings()), JsonSerializer.Serialize(staged.CaptureBindings()));
            Assert.Equal(full.DesiredCells.Count, staged.DesiredCells.Count);
            foreach (var (cell, expected) in full.DesiredCells)
            {
                var actual = staged.DesiredCells[cell];
                Assert.Equal(expected with { Contributors = actual.Contributors }, actual);
                Assert.Equal(expected.Contributors.ToArray(), actual.Contributors.ToArray());
            }
            original = staged;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void PreparedRowsArePrivateUntilACompleteRebuildAndCannotBeTakenTwice(int rows)
    {
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        var tree = Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"));
        var building = Project(BuildingId, 11, TimberbornMaterialPart.Building("SmallWarehouse.IronTeeth"));
        source.Reconcile([tree, building], []);
        Assert.Equal(4, source.SourceRows);
        for (int i = 0; i < rows; i++)
        {
            Assert.Equal(1, source.PrepareCopy(1));
            Assert.Equal(i + 1, source.PreparedRows);
            Assert.Equal(TreeId, source.ResolveCell(10).Owner!.Value.EntityId);
        }
        if (rows == 4) Assert.Equal(0, source.PrepareCopy(1));
        var cut = source.Rebuild(source.Baseline, [building]);
        Assert.Equal(0, source.PreparedRows);
        var demolished = source.Rebuild(source.Baseline, [tree]);
        Assert.Null(cut.ResolveCell(10).Owner);
        Assert.Equal(BuildingId, cut.ResolveCell(11).Owner!.Value.EntityId);
        Assert.Null(demolished.ResolveCell(11).Owner);
        Assert.Equal(TreeId, demolished.ResolveCell(10).Owner!.Value.EntityId);
        Assert.Equal(2, source.DesiredCells.Count);
    }

    [Fact]
    public void SuccessfulReconciliationInvalidatesUnfinishedWorkAndRejectedDraftDoesNotLeak()
    {
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        var tree = Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"));
        source.Reconcile([tree], []);
        source.PrepareCopy(1);
        source.Reconcile([], [TreeId]);
        Assert.Equal(0, source.PreparedRows);
        source.PrepareCopy(10);
        var invalid = Project(BuildingId, Grid.CellCount, TimberbornMaterialPart.Infrastructure());
        Assert.Throws<ArgumentOutOfRangeException>(() => source.Rebuild(source.Baseline, [tree, invalid]));
        Assert.Equal(0, source.PreparedRows);
        Assert.False(source.HasEntityBinding(BuildingId));
        Assert.Null(source.ResolveCell(10).Owner);
        Assert.Equal(TreeId, source.Rebuild(source.Baseline, [tree]).ResolveCell(10).Owner!.Value.EntityId);
    }

    [Fact]
    public void RejectedRebuildDoesNotConsumeSlotsOrRetireOwners()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var pine = Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"));
        original.Reconcile([pine], []);
        var saved = original.CaptureBindings();
        var invalid = new TimberbornMaterialProjection(TreeId, [Slot(1, 11), Slot(2, Grid.CellCount)], pine.Parts);
        Assert.Throws<ArgumentOutOfRangeException>(() => original.Rebuild(new(Grid, []), [invalid]));
        Assert.Throws<ArgumentException>(() => original.Rebuild(new(Grid, []), [pine, pine]));
        Assert.Throws<ArgumentException>(() => original.Rebuild(new(new(2, 2, 2), []), [pine]));
        Assert.Same(saved, original.CaptureBindings());
        var again = original.Rebuild(new(Grid, []), [pine]);
        Assert.Equal(original.ResolveCell(10).Owner, again.ResolveCell(10).Owner);
        Assert.Single(Assert.Single(again.CaptureBindings().Entities).Slots);
    }

    [Fact]
    public void PartialUpdateKeepsHiddenContributorsAndRevealsNewWaterOnlyAfterRemoval()
    {
        var original = new TimberbornNativeMaterialRegistry(Grid, []);
        var pine = Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"));
        var building = Project(BuildingId, 10, TimberbornMaterialPart.Building("SmallWarehouse.IronTeeth"));
        original.Reconcile([pine, building], []);
        var environment = new TimberbornInitialEnvironmentCapture(Grid, [], [], [new(10, 0, 0, 4, .2f, 0, 0)]);
        var updates = new MaterialLayoutUpdates { RefreshBaseline = true };
        updates.RefreshMaterial(new(BuildingId, "SmallWarehouse.IronTeeth", TimberbornInitialBodyShape.Stockpile,
            [Slot(0, 10)], [], [new(new(TimberbornNativeInventoryRole.Stockpile, "Stockpile"), true,
                [new("Log", 2)])], [new("Log", 3)]));
        original.PrepareCopy(1);
        var staged = original.WithUpdates(updates, environment);
        Assert.Equal(0, original.PreparedRows);
        Assert.True(staged.ResolveCell(10).HasSameEntityStorageComposite);
        Assert.Equal(2, staged.ResolveCell(10).Contributors.Count);
        Assert.Equal(BuildingId, staged.ResolveCell(10).Owner!.Value.EntityId);
        staged.Reconcile([], [BuildingId]);
        Assert.Equal(TreeId, staged.ResolveCell(10).Owner!.Value.EntityId);
        staged.Reconcile([], [TreeId]);
        Assert.Equal(FireSimBaselineDefinition.Water.PackedMaterial, (uint)staged.ResolveCell(10).PackedDefinition);
        Assert.Equal(BuildingId, original.ResolveCell(10).Owner!.Value.EntityId);
        Assert.False(original.ResolveCell(10).HasSameEntityStorageComposite);
        Assert.Equal(FireSimBaselineDefinition.Empty, original.GetBaselineDefinition(10));
    }

    [Fact]
    public void PublishedBindingsStayImmutableAcrossReconciliationAndRestore()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile([Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"))], []);
        var before = registry.CaptureBindings();
        Assert.Same(before, registry.CaptureBindings());
        Assert.Throws<NotSupportedException>(() => ((IList<TimberbornMaterialEntityBinding>)before.Entities).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<TimberbornMaterialSlotBinding>)before.Entities[0].Slots).Clear());
        registry.Reconcile([new(TreeId, [Slot(0, 10), Slot(1, 11)], [TimberbornMaterialPart.Tree("Pine")])], []);
        var after = registry.CaptureBindings();
        Assert.Single(before.Entities[0].Slots); Assert.Equal(2, after.Entities[0].Slots.Count);
        Assert.Equal(before.Entities[0].TargetId, after.Entities[0].TargetId);
        Assert.Equal(before.Entities[0].Slots[0], after.Entities[0].Slots[0]);
        var restored = new TimberbornNativeMaterialRegistry(Grid, []);
        var empty = restored.CaptureBindings();
        var input = after with { Entities = after.Entities.Select(entity => entity with { Slots = entity.Slots.ToArray() }).ToArray() };
        restored.RestoreBindings(input);
        var saved = restored.CaptureBindings();
        ((TimberbornMaterialSlotBinding[])input.Entities[0].Slots)[0] = new(new(9, 9, 9), 99);
        Assert.Empty(empty.Entities);
        Assert.Equal(after.Entities[0].Slots, saved.Entities[0].Slots);
        Assert.Same(saved, restored.CaptureBindings());
    }

    [Fact]
    public void OneGuidOwnsCompositeProfileAndPackedDefinitionWhileLowerContributorSurvives()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, new[] { 10 });
        var structure = TimberbornMaterialPart.Building("LumberMill.Folktails");
        var stock = TimberbornMaterialPart.StoredGood("Log");
        registry.Reconcile(new[] { Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine")), Project(BuildingId, 10, structure, stock) }, Array.Empty<Guid>());
        var cell = registry.ResolveCell(10);
        Assert.Equal(BuildingId, cell.Owner!.Value.EntityId);
        Assert.Equal(structure.MaterialClass, cell.Profile.MaterialClass);
        Assert.Equal(Math.Min(15, structure.InitialFuel + stock.InitialFuel), PackedCell.Fuel(cell.PackedDefinition));
        Assert.True(cell.HasSameEntityStorageComposite);
        Assert.Equal(2, cell.Contributors.Count);
        var treeOwner = cell.Contributors.Single(contributor => contributor.Owner.EntityId == TreeId).Owner;
        Assert.NotEqual(cell.Owner.Value.TargetId, treeOwner.TargetId);
        registry.Reconcile(Array.Empty<TimberbornMaterialProjection>(), new[] { BuildingId });
        Assert.Equal(treeOwner, registry.ResolveCell(10).Owner);
        registry.Reconcile(Array.Empty<TimberbornMaterialProjection>(), new[] { TreeId });
        Assert.Null(registry.ResolveCell(10).Owner);
        Assert.Equal(1, PackedCell.Terrain(registry.ResolveCell(10).PackedDefinition));
        Assert.Equal(WildfireMaterialClass.Terrain, registry.ResolveCell(10).Profile.MaterialClass);
        Assert.Equal(WildfireMaterialClass.Empty, registry.ResolveCell(11).Profile.MaterialClass);
        Assert.Equal(0, PackedCell.Terrain(registry.ResolveCell(11).PackedDefinition));
    }

    [Fact]
    public void NewMaterialGenerationKeepsOriginalOriginAndAllocatesDistinctDurableSlots()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile([Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine"))], []);
        var original = registry.ResolveCell(10).Owner!.Value;
        var oldBindings = registry.CaptureBindings();
        var harvest = new TimberbornMaterialProjection(TreeId, [Slot(0, 10)], [TimberbornMaterialPart.StoredGood("Log")], 1);
        registry.Reconcile([harvest], []);
        var next = registry.ResolveCell(10).Owner!.Value;
        Assert.Equal(original.TargetId, next.TargetId);
        Assert.NotEqual(original.SlotId, next.SlotId);
        Assert.Equal(0u, registry.GetMaterialGeneration(original.TargetId, original.SlotId));
        Assert.Equal(1u, registry.GetMaterialGeneration(next.TargetId, next.SlotId));
        Assert.True(registry.IsSlotBound(original.TargetId, original.SlotId));
        Assert.Equal(1, oldBindings.Version);
        Assert.Equal(2, registry.CaptureBindings().Version);
        var restored = new TimberbornNativeMaterialRegistry(Grid, []);
        restored.RestoreBindings(registry.CaptureBindings());
        restored.Reconcile([new(TreeId, [Slot(0, 11)], harvest.Parts, 1)], []);
        Assert.Equal(next, restored.ResolveCell(11).Owner);
        Assert.Equal(registry.CaptureBindings().Entities.Single().Slots, restored.CaptureBindings().Entities.Single().Slots);
    }

    [Fact]
    public void CompositePreservesInitialStorageAdditionWithoutChangingStructureProfile()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        var infrastructure = TimberbornMaterialPart.Infrastructure();
        var stock = TimberbornMaterialPart.StoredGood("Log");
        registry.Reconcile(new[] { Project(BuildingId, 10, infrastructure, stock) }, Array.Empty<Guid>());
        var resolved = registry.ResolveCell(10);
        Assert.True(stock.InitialFuel > 0);
        Assert.Equal(stock.InitialFuel, PackedCell.Fuel(resolved.PackedDefinition));
        Assert.Equal(infrastructure.MaterialClass, resolved.Profile.MaterialClass);
        Assert.True(resolved.HasSameEntityStorageComposite);
    }

    [Fact]
    public void MaterialClassComesFromSameFuelWinnerInsteadOfLargestTargetToken()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        var tree = TimberbornMaterialPart.Tree("Pine");
        var crop = TimberbornMaterialPart.Crop("Carrot");
        Assert.True(tree.InitialFuel > crop.InitialFuel);
        registry.Reconcile(new[] { Project(TreeId, 10, tree), Project(BuildingId, 10, crop) }, Array.Empty<Guid>());
        var resolved = registry.ResolveCell(10);
        Assert.Equal(TreeId, resolved.Owner!.Value.EntityId);
        Assert.Equal(tree.InitialFuel, PackedCell.Fuel(resolved.PackedDefinition));
        Assert.Equal(tree.MaterialClass, resolved.Profile.MaterialClass);
        Assert.True(resolved.Contributors.Single(contributor => contributor.Owner.EntityId == BuildingId).Owner.TargetId > resolved.Owner.Value.TargetId);
    }

    [Fact]
    public void AddingOrHidingLocalFootprintSlotsDoesNotRenumberKnownSlots()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        var parts = new[] { TimberbornMaterialPart.Tree("Pine") };
        registry.Reconcile(new[] { new TimberbornMaterialProjection(TreeId, new[] { Slot(1, 10) }, parts) }, Array.Empty<Guid>());
        var known = registry.ResolveCell(10).Owner!.Value;
        registry.Reconcile(new[] { new TimberbornMaterialProjection(TreeId, new[] { Slot(0, 11), Slot(1, 12) }, parts) }, Array.Empty<Guid>());
        Assert.Equal(known, registry.ResolveCell(12).Owner);
        var added = registry.ResolveCell(11).Owner!.Value;
        Assert.Equal(known.TargetId, added.TargetId);
        Assert.NotEqual(known.SlotId, added.SlotId);
        registry.Reconcile(new[] { new TimberbornMaterialProjection(TreeId, new[] { Slot(0, 11) }, parts) }, Array.Empty<Guid>());
        Assert.Equal(2, registry.CaptureBindings().Entities.Single().Slots.Count);
        // A binding alone is not GPU history; first activation also checks exact pair membership.
    }

    [Fact]
    public void OverhangKeepsTheTankAndItsWaterTogetherAsAHiddenContributor()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        var overhang = TimberbornMaterialPart.Building("Overhang2x1.IronTeeth");
        var tank = TimberbornMaterialPart.Building("SmallTank.IronTeeth");
        var water = TimberbornMaterialPart.StoredGood("Water");
        registry.Reconcile([Project(TreeId, 10, tank, water), Project(BuildingId, 10, overhang)], []);

        var covered = registry.ResolveCell(10);
        Assert.Equal(2, covered.Contributors.Count);
        Assert.Equal(BuildingId, covered.Owner!.Value.EntityId);
        Assert.False(covered.HasSameEntityStorageComposite);
        Assert.Equal(overhang.InitialFuel, PackedCell.Fuel(covered.PackedDefinition));

        registry.Reconcile([], [BuildingId]);
        var revealed = registry.ResolveCell(10);
        Assert.Equal(TreeId, revealed.Owner!.Value.EntityId);
        Assert.True(revealed.HasSameEntityStorageComposite);
        Assert.Equal(tank.InitialFuel, PackedCell.Fuel(revealed.PackedDefinition));
    }

    [Fact]
    public void RejectedCrossOwnerStockMixCannotPartiallyMoveRemoveOrAllocate()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        registry.Reconcile(new[] { Project(BuildingId, 10, TimberbornMaterialPart.Building("LumberMill.Folktails")),
            Project(TreeId, 11, TimberbornMaterialPart.Tree("Pine")) }, Array.Empty<Guid>());
        string before = JsonSerializer.Serialize(registry.CaptureBindings());
        Assert.Throws<InvalidOperationException>(() => registry.Reconcile(new[] {
            Project(BuildingId, 20, TimberbornMaterialPart.Building("LumberMill.Folktails")),
            Project(Guid.NewGuid(), 20, TimberbornMaterialPart.StoredGood("Log")) }, new[] { TreeId }));
        Assert.Equal(before, JsonSerializer.Serialize(registry.CaptureBindings()));
        foreach (var binding in registry.CaptureBindings().Entities)
        {
            Assert.True(registry.TryResolveOrigin(binding.TargetId, out Guid origin));
            Assert.Equal(binding.EntityId, origin);
        }
        Assert.False(registry.TryResolveOrigin(registry.CaptureBindings().NextTargetId, out _));
        Assert.Equal(BuildingId, registry.ResolveCell(10).Owner!.Value.EntityId);
        Assert.Equal(TreeId, registry.ResolveCell(11).Owner!.Value.EntityId);
        Assert.Null(registry.ResolveCell(20).Owner);
    }

    [Fact]
    public void BindingsRoundTripRetainsHiddenRemovedAndReorderedLocalSlots()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        var parts = new[] { TimberbornMaterialPart.Tree("Pine") };
        var footprint = new[] { Slot(0, 10), Slot(1, 11) };
        registry.Reconcile(new[] { new TimberbornMaterialProjection(TreeId, footprint, parts) }, Array.Empty<Guid>());
        var first = registry.ResolveCell(10).Owner;
        var second = registry.ResolveCell(11).Owner;
        registry.Reconcile(Array.Empty<TimberbornMaterialProjection>(), new[] { TreeId });
        var snapshot = JsonSerializer.Deserialize<TimberbornMaterialBindingSnapshot>(JsonSerializer.Serialize(registry.CaptureBindings()))!;
        var restored = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        restored.RestoreBindings(snapshot);
        restored.Reconcile(new[] { new TimberbornMaterialProjection(TreeId, new[] { Slot(1, 30), Slot(0, 31) }, parts) }, Array.Empty<Guid>());
        Assert.Equal(first, restored.ResolveCell(31).Owner);
        Assert.Equal(second, restored.ResolveCell(30).Owner);
        Assert.NotEqual(first!.Value.SlotId, second!.Value.SlotId);
        // This identity round-trip contains no current fuel/archive and cannot authorize GPU Fresh.
    }

    [Fact]
    public void EquivalentContributorEnumerationSelectsSameGuidProfileAndBits()
    {
        var projections = new[] { Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine")),
            Project(BuildingId, 10, TimberbornMaterialPart.Tree("Pine")) };
        var first = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        var second = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        first.Reconcile(projections, Array.Empty<Guid>());
        second.Reconcile(projections.Reverse(), Array.Empty<Guid>());
        Assert.Equal(first.ResolveCell(10).Owner, second.ResolveCell(10).Owner);
        Assert.Equal(first.ResolveCell(10).Profile, second.ResolveCell(10).Profile);
        Assert.Equal(first.ResolveCell(10).PackedDefinition, second.ResolveCell(10).PackedDefinition);
    }

    [Fact]
    public void NewEntityAtSameCellGetsNewTokenAndInvalidFootprintLeavesPriorOwner()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        registry.Reconcile(new[] { Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine")) }, Array.Empty<Guid>());
        uint prior = registry.ResolveCell(10).Owner!.Value.TargetId;
        Assert.Throws<ArgumentOutOfRangeException>(() => registry.Reconcile(new[] {
            Project(BuildingId, Grid.CellCount, TimberbornMaterialPart.Crop("Carrot")) }, new[] { TreeId }));
        Assert.Equal(prior, registry.ResolveCell(10).Owner!.Value.TargetId);
        registry.Reconcile(new[] { Project(BuildingId, 10, TimberbornMaterialPart.Crop("Carrot")) }, new[] { TreeId });
        Assert.NotEqual(prior, registry.ResolveCell(10).Owner!.Value.TargetId);
    }

    [Fact]
    public void ConflictingPersistedTokensFailBeforeRestorePublishes()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        var slots = new[] { new TimberbornMaterialSlotBinding(new(0, 0, 0), 1) };
        Assert.Throws<ArgumentException>(() => registry.RestoreBindings(new TimberbornMaterialBindingSnapshot(1, 2,
            new[] { new TimberbornMaterialEntityBinding(TreeId, 1, 2, slots), new TimberbornMaterialEntityBinding(BuildingId, 1, 2, slots) })));
        Assert.Empty(registry.CaptureBindings().Entities);
        Assert.False(registry.TryResolveOrigin(1, out _));
    }

    [Fact]
    public void OriginLookupRetainsHiddenAndRemovedOwnersAcrossRestore()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        registry.Reconcile(new[] { Project(TreeId, 10, TimberbornMaterialPart.Tree("Pine")),
            Project(BuildingId, 10, TimberbornMaterialPart.Building("LumberMill.Folktails")) }, Array.Empty<Guid>());
        var tree = registry.ResolveCell(10).Contributors.Single(value => value.Owner.EntityId == TreeId).Owner;
        Assert.Equal(BuildingId, registry.ResolveCell(10).Owner!.Value.EntityId);
        Assert.True(registry.TryResolveOrigin(tree.TargetId, out Guid hidden));
        Assert.Equal(TreeId, hidden);
        registry.Reconcile(Array.Empty<TimberbornMaterialProjection>(), new[] { TreeId });
        var restored = new TimberbornNativeMaterialRegistry(Grid, Array.Empty<int>());
        restored.RestoreBindings(registry.CaptureBindings());
        Assert.True(restored.TryResolveOrigin(tree.TargetId, out Guid removed));
        Assert.Equal(TreeId, removed);
        Assert.Null(restored.ResolveCell(10).Owner);
        Assert.False(restored.TryResolveOrigin(0, out _));
        Assert.False(restored.TryResolveOrigin(registry.CaptureBindings().NextTargetId, out _));
    }

    private static TimberbornMaterialFootprintSlot Slot(int localX, int cell) => new(new(localX, 0, 0), cell);
    private static TimberbornMaterialProjection Project(Guid id, int cell, params TimberbornMaterialPart[] parts) => new(id, new[] { Slot(0, cell) }, parts);
}
