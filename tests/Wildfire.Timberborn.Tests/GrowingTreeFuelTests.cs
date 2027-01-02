using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;
using Planner = Wildfire.Timberborn.Mapping.TimberbornDesiredMaterialReconciliation;

namespace Wildfire.Timberborn.Tests;

public sealed class GrowingTreeFuelTests
{
    private static readonly FireGrid Grid = new(1, 1, 3);
    private static readonly Guid Tree = new("00000000-0000-0000-0000-000000000011");
    private static readonly Dictionary<Guid, OwnedBodyRetention> Owners = new() { [Tree] = OwnedBodyRetention.RetainedBody };

    private static RetiredDetachmentSimulatorFixture EmptyField() =>
        new(new(1, Grid, 0, FireSimParameters.Default, 17, new ushort[3], new uint[3], new uint[3],
            new uint[3], new uint[3], new(0, [], []), []));


    private static TimberbornInitialMaterialBody Pine(float? progress) =>
        new(Tree, "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 2), 2), new(new(0, 0, 0), 0), new(new(0, 0, 1), 1)],
            [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", 0, "Log", 2, false, false)], [], null,
            isHarvestedTree: false, treeGrowth: progress);

    private static TimberbornOwnedRestoreObservation Observe(TimberbornInitialMaterialBody tree, float progress, bool dead = false)
    {
        var environment = TimberbornInitialEnvironmentCapture.ForOwnedDomain(new(Grid, new(1, 1, 1)), [], [], []);
        var world = new TimberbornInitialWorldCapture(Grid, [tree], [], [], environment, new([new(Tree, [])]));
        return new(world, (_, roles) => new(roles, null, dead, true, progress, false, false, false));
    }

    [Fact]
    public void StagingRejectsSameIdReplacementsAndCannotCarryAReadingIntoAnotherWalk()
    {
        var tree = Pine(.1f);
        var replacement = Pine(.2f);
        var original = Observe(tree, .1f).States[0];
        var current = Observe(replacement, .2f).States[0];
        using var readings = new Wildfire.Timberborn.Runtime.PlantReadings(3);
        readings.Set(2, tree, original);
        Assert.Same(original, readings.Find(2, tree));
        Assert.Throws<InvalidOperationException>(() => readings.Find(2, replacement));

        readings.Set(2, replacement, current);
        Assert.Same(current, readings.Find(2, replacement));
        readings.Set(2, replacement, null);
        Assert.Null(readings.Find(2, replacement));

        readings.Set(0, tree, original);
        readings.Set(2, replacement, current);
        using var concurrent = new Wildfire.Timberborn.Runtime.PlantReadings(3);
        Assert.Null(concurrent.Find(2, replacement));
        Assert.Same(current, readings.Find(2, replacement));
        readings.Dispose();
        using var next = new Wildfire.Timberborn.Runtime.PlantReadings(3);
        Assert.Null(next.Find(0, tree));
        Assert.Null(next.Find(2, replacement));
    }

    [Fact]
    public void ExactGrowthAndDeathCanRepeatOnlyForTheSameStandingTreeAndRoles()
    {
        var readings = new PlantObservationCache();
        var tree = Pine(.1f);
        var roles = new TimberbornBodyInventoryDeclarations(Tree, []);
        var first = readings.ObserveStanding(tree, roles, .1f, false);
        Assert.NotNull(first);
        Assert.Same(first, readings.ObserveStanding(tree, roles, .1f, false));
        Assert.Equal(.2f, readings.ObserveStanding(tree, roles, .2f, false)!.InitialGrowthProgress);
        Assert.Equal(.1f, first.InitialGrowthProgress);
        Assert.True(readings.ObserveStanding(tree, roles, .2f, true)!.IsDead);
        Assert.Null(readings.ObserveStanding(tree, roles, .34f, true));
        Assert.Null(readings.ObserveStanding(Pine(.7f), roles, .2f, true));

        var replacement = new TimberbornBodyInventoryDeclarations(Tree, []);
        Assert.Same(replacement.Declarations, readings.ObserveStanding(tree, replacement, .2f, true)!.Inventories);
        var remnant = new NativePlantState(TimberbornInitialCaptureExclusion.TreeLeftover, true, true, .2f, false, true, true);
        readings.Observe(remnant, replacement);
        var standing = readings.ObserveStanding(tree, replacement, .2f, true);
        Assert.NotNull(standing);
        Assert.Null(standing.Exclusion);
        Assert.False(standing.SupportsHarvestedTreeStock);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeGrowthCanExposeANewFuelLayerWithoutHasGrown(bool ashBonus)
    {
        var plant = new NativeAshGrowthFixture(duration: 2f) { Day = .666f };
        var tree = Pine(plant.Progress);
        var roles = new TimberbornBodyInventoryDeclarations(Tree, []);
        var readings = new PlantObservationCache();
        Assert.Equal(1, tree.FuelHeight);
        Assert.NotNull(readings.ObserveStanding(tree, roles, plant.Progress, false));

        // Start just below one third. Either the clock or the bonus alone can cross it.
        if (ashBonus) Assert.True(plant.Advance(.01f));
        else plant.Day += .01f;

        Assert.Equal(0, plant.Completed);
        Assert.Null(readings.ObserveStanding(tree, roles, plant.Progress, false));
        var refreshed = Pine(plant.Progress);
        Assert.Equal(2, refreshed.FuelHeight);
        Assert.Equal(plant.Progress, readings.ObserveStanding(refreshed, roles, plant.Progress, false)!.InitialGrowthProgress);
    }

    [Theory]
    [InlineData(0f, 1)]
    [InlineData(.00249928236f, 1)]
    [InlineData(.333f, 1)]
    [InlineData(.334f, 2)]
    [InlineData(.666f, 2)]
    [InlineData(.667f, 3)]
    [InlineData(1f, 3)]
    [InlineData(null, 3)]
    public void GrowthExposesOnlyContiguousLayersWithoutChangingPlacement(float? growth, int height)
    {
        var tree = Pine(growth);
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile([tree.Material], []);
        Assert.Equal(3, Assert.Single(registry.CaptureBindings().Entities).Slots.Count);
        Assert.Equal(Enumerable.Range(0, height), registry.DesiredCells.Keys.Order());
        Assert.Equal(8 * height, registry.DesiredCells.Values.Sum(cell => PackedCell.Fuel(cell.PackedDefinition)));
    }

    [Fact]
    public void OnlyCrossingALayerBoundaryRequiresNewMaterial()
    {
        var seedling = Pine(.002f);
        Assert.True(seedling.MatchesFuelHeight(.30f));
        Assert.False(seedling.MatchesFuelHeight(.36f));
        Assert.False(seedling.MatchesFuelHeight(null));
        Assert.False(Pine(1).MatchesFuelHeight(.66f));
        Assert.True(Pine(.7f).MatchesFuelHeight(null));
        Assert.True(seedling.SameReadings(Pine(.30f)));
        Assert.False(seedling.SameReadings(Pine(.36f)));
        Assert.True(Pine(.7f).SameReadings(Pine(1)));
    }

    [Fact]
    public void RestoredSaplingActivatesEachNewLayerOnceAndNeverRefillsBurnedWood()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile([Pine(.1f).Material], []);
        var original = registry.CaptureBindings();
        using var simulator = EmptyField();
        void Activate(int cell)
        {
            var batch = Planner.Plan(registry, Owners, simulator, [Tree])!;
            Assert.Equal(cell, Assert.Single(batch.Requests).CellIndex);
            Assert.NotNull(simulator.TryHandoffMaterial(batch, receipt => Assert.True(receipt.Accepted)));
            Assert.Null(Planner.Plan(registry, Owners, simulator, [Tree]));
        }

        Activate(0);
        simulator.RegisterChange(new(0, SetFuel: 2));
        simulator.Tick();
        registry = new(Grid, []);
        registry.RestoreBindings(original);
        registry.Reconcile([Pine(.1f).Material], []);
        var originalTree = registry;
        var updates = new MaterialLayoutUpdates();
        updates.RefreshMaterial(Pine(.45f));
        registry = registry.WithUpdates(updates, new(Grid, [], [], []));
        Assert.Null(originalTree.ResolveCell(1).Owner);
        Assert.Same(originalTree.CaptureBindings(), registry.CaptureBindings());
        Activate(1);
        registry = registry.Rebuild(registry.Baseline, [Pine(.9f).Material]);
        Activate(2);
        var field = simulator.CaptureSnapshot();
        Assert.Equal([2, 8, 8], field.Cells.Select(cell => (int)PackedCell.Fuel(cell)));
        Assert.Equal(new uint[] { 1, 2, 3 }, field.SlotIds);
    }

    [Theory]
    [InlineData(.49f)]
    [InlineData(.99f)]
    public void NewlyExposedLayersMatchCompletePlanAndKeepSpentTrunk(float growth)
    {
        using var simulator = EmptyField();
        var prior = new TimberbornNativeMaterialRegistry(Grid, []);
        prior.Reconcile([Pine(.1f).Material], []);
        var first = Planner.Plan(prior, Owners, simulator, [Tree])!;
        simulator.TryHandoffMaterial(first, receipt => Assert.True(receipt.Accepted));
        simulator.RegisterChange(new(0, SetFuel: 2));
        simulator.Tick();
        var field = simulator.CaptureSnapshot();
        var updates = new MaterialLayoutUpdates();
        var tree = Pine(growth);
        updates.RefreshMaterial(tree);
        var next = prior.WithUpdates(updates, new(Grid, [], [], []));

        Assert.Null(TimberbornTreeGrowth.Plan(prior, next, updates, Observe(tree, growth, dead: true), field, simulator));
        Assert.Null(TimberbornTreeGrowth.Plan(prior, next, updates, Observe(Pine(.1f), .1f), field, simulator));
        var local = TimberbornTreeGrowth.Plan(prior, next, updates, Observe(tree, growth), field, simulator)!;
        var complete = Planner.Plan(next, Owners, simulator, [Tree])!;
        Assert.Equal(complete.Token, local.Token);
        Assert.Equal(complete.Requests.Select(Describe), local.Requests.Select(Describe));
        simulator.TryHandoffMaterial(local, receipt => Assert.True(receipt.Accepted));
        Assert.Equal(2, PackedCell.Fuel(simulator.CaptureSnapshot().Cells[0]));
        Assert.Null(Planner.Plan(next, Owners, simulator, [Tree]));
    }

    private static object Describe(FireSimMaterialHandoffRequest request) => new
    {
        request.CellIndex, request.Mode, request.Expected, request.Incoming,
        request.PackedMaterial, request.CompanionMaterial
    };

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    public void GrowthAroundStumpsRequiresHarvestReviewOnlyForAMatchingOwner(int? changedStump)
    {
        const int count = 9;
        var grid = new FireGrid(count, 1, 3);
        var environment = TimberbornInitialEnvironmentCapture.ForOwnedDomain(new(grid, new(count, 1, 1)), [], [], []);
        var ids = Enumerable.Range(1, count).Select(n => new Guid(n, 0, 0, new byte[8])).ToArray();
        var roles = new TimberbornInventoryDeclarationCapture(ids.Select(id => new TimberbornBodyInventoryDeclarations(id, [])));
        var yields = Pine(.1f).Yields;
        TimberbornInitialMaterialBody At(int x, float growth) =>
            new(ids[x], "Pine", TimberbornInitialBodyShape.Tree,
                [new(new(0, 0, 0), x), new(new(0, 0, 1), x + count), new(new(0, 0, 2), x + 2 * count)],
                yields, [], null, isHarvestedTree: false, treeGrowth: growth);

        var original = new TimberbornInitialWorldCapture(grid, Enumerable.Range(0, count).Select(i => At(i, .1f)),
            [], [], environment, roles);
        int[] growing = [1, 3, 4, 7];
        var refreshed = original.RefreshBodies(growing.Select(i =>
            new TimberbornInitialWorldCapture.BodyRefresh(i, At(i, .5f), roles.Bodies[i])).ToArray())!;
        var independent = new TimberbornInitialWorldCapture(grid, refreshed.Bodies.Reverse(), [], [], environment, roles);

        // Excluded rows before, between and after the changed owners must
        // not hide a material change on a stump or implicate its neighbors.
        TimberbornOwnedRestoreObservation Read(TimberbornInitialWorldCapture world) =>
            new(world, (body, declarations) =>
            {
                int slot = body.Footprint[0].CellIndex;
                bool stump = slot is 0 or 2 or 6 or 8 || slot == changedStump;
                return new(declarations, stump ? TimberbornInitialCaptureExclusion.TreeLeftover : null,
                    stump, true, body.FuelHeight == 1 ? .1f : .5f, false, stump, false);
            });

        var before = Read(original);
        var expected = changedStump is null ? MaterialLayoutChange.None : MaterialLayoutChange.Harvest;
        foreach (var after in new[] { refreshed, independent })
        {
            var changes = new MaterialLayoutUpdates();
            Assert.Equal(expected, before.CompareLayout(Read(after), changes));
            Assert.Equal(growing.Select(i => ids[i]), changes.MaterialChanges.Select(body => body.EntityId));
        }
    }

    [Fact]
    public void ConcurrentGrowthKeepsSpentTrunksAndRequiresEveryTreeToQualify()
    {
        var grid = new FireGrid(2, 1, 3);
        var west = new Guid("00000000-0000-0000-0000-000000000012");
        var owners = new Dictionary<Guid, OwnedBodyRetention>(Owners) { [west] = OwnedBodyRetention.RetainedBody };
        var environment = TimberbornInitialEnvironmentCapture.ForOwnedDomain(new(grid, new(2, 1, 1)), [], [], []);
        TimberbornInitialMaterialBody TreeAt(int x, float growth) =>
            new(x == 0 ? west : Tree, "Pine", TimberbornInitialBodyShape.Tree,
                [new(new(0, 0, 0), x), new(new(0, 0, 1), x + 2), new(new(0, 0, 2), x + 4)],
                Pine(growth).Yields, [], null, isHarvestedTree: false, treeGrowth: growth);
        TimberbornOwnedRestoreObservation Pair(float growth, bool dead = false)
        {
            var world = new TimberbornInitialWorldCapture(grid, [TreeAt(0, growth), TreeAt(1, growth)],
                [], [], environment, new([new(Tree, []), new(west, [])]));
            return new(world, (body, roles) => new(roles, null, dead && body.EntityId == west,
                true, growth, false, false, false));
        }

        var start = Pair(.1f);
        var prior = new TimberbornNativeMaterialRegistry(grid, []);
        prior.Reconcile(start.RetainedBodies.Select(body => body.Material), []);
        using var simulator = new RetiredDetachmentSimulatorFixture(new(1, grid, 0, FireSimParameters.Default,
            17, new ushort[6], new uint[6], new uint[6], new uint[6], new uint[6], new(0, [], []), []));
        var first = Planner.Plan(prior, owners, simulator, [Tree, west])!;
        simulator.TryHandoffMaterial(first, receipt => Assert.True(receipt.Accepted));
        simulator.RegisterChange(new(0, SetFuel: 1));
        simulator.RegisterChange(new(1, SetFuel: 3));
        simulator.Tick();
        var field = simulator.CaptureSnapshot();

        FireSimMaterialHandoffBatch? Plan(TimberbornOwnedRestoreObservation current)
        {
            var updates = new MaterialLayoutUpdates();
            Assert.Equal(MaterialLayoutChange.None, start.CompareLayout(current, updates));
            Assert.Equal(2, updates.Plants);
            var next = prior.WithUpdates(updates, environment);
            return TimberbornTreeGrowth.Plan(prior, next, updates, current, field, simulator);
        }

        // The eastern tree comes first in owner order. A dead western tree
        // invalidates the entire batch, including those earlier additions.
        Assert.Null(Plan(Pair(.9f, dead: true)));
        var grown = Pair(.9f);
        var local = Plan(grown);
        Assert.NotNull(local);
        var rebuilt = prior.Rebuild(prior.Baseline, grown.RetainedBodies.Select(body => body.Material).ToArray());
        var complete = Planner.Plan(rebuilt, owners, simulator, [Tree, west])!;
        Assert.Equal(complete.Token, local.Token);
        Assert.Equal([2, 3, 4, 5], local.Requests.Select(r => r.CellIndex));
        Assert.Equal(complete.Requests.Select(Describe), local.Requests.Select(Describe));
        simulator.TryHandoffMaterial(local, receipt => Assert.True(receipt.Accepted));
        Assert.Equal([1, 3, 8, 8, 8, 8], simulator.CaptureSnapshot().Cells.Select(cell => (int)PackedCell.Fuel(cell)));
        Assert.Null(Planner.Plan(rebuilt, owners, simulator, [Tree, west]));
    }

    [Fact]
    public void PreGrowthSaveArchivesTheUpperLayersAndReturnsOnlyTheirUnspentFuel()
    {
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        using var simulator = EmptyField();
        void Commit(float? growth)
        {
            registry.Reconcile([Pine(growth).Material], []);
            var batch = Planner.Plan(registry, Owners, simulator, [Tree])!;
            Assert.NotNull(simulator.TryHandoffMaterial(batch, receipt => Assert.True(receipt.Accepted)));
        }

        Commit(null);
        simulator.RegisterChange(new(1, SetFuel: 3));
        simulator.RegisterChange(new(2, SetFuel: 0));
        simulator.Tick();
        Commit(.21f);
        var dormant = simulator.CaptureSnapshot();
        Assert.Equal(2, dormant.MaterialAuthority.Archives.Length);
        Assert.Equal([8, 0, 0], dormant.Cells.Select(cell => (int)PackedCell.Fuel(cell)));
        var updates = new MaterialLayoutUpdates();
        var tree = Pine(.8f);
        updates.RefreshMaterial(tree);
        var next = registry.WithUpdates(updates, new(Grid, [], [], []));
        Assert.Null(TimberbornTreeGrowth.Plan(registry, next, updates, Observe(tree, .8f), dormant, simulator));
        Commit(.8f);
        var grown = simulator.CaptureSnapshot();
        Assert.Empty(grown.MaterialAuthority.Archives);
        Assert.Equal([8, 3, 0], grown.Cells.Select(cell => (int)PackedCell.Fuel(cell)));
    }
}
