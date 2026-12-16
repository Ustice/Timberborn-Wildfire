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
        Commit(.8f);
        var grown = simulator.CaptureSnapshot();
        Assert.Empty(grown.MaterialAuthority.Archives);
        Assert.Equal([8, 3, 0], grown.Cells.Select(cell => (int)PackedCell.Fuel(cell)));
    }
}
