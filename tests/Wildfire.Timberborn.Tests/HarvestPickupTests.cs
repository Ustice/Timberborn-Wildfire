using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class HarvestPickupTests
{
    private static readonly Guid Oak = new(1, 0, 0, new byte[8]);
    private static readonly Guid Pine = new(2, 0, 0, new byte[8]);
    private static readonly TimberbornMaterialBaseline Terrain = new(new(3, 1, 1), [new(0, FireSimBaselineDefinition.OpenSoil)]);
    private static TimberbornMaterialProjection Logs(int cell = 0) =>
        new(Oak, [new(new(0, 0, 0), cell)], [TimberbornMaterialPart.StoredGood("Log")], 1);
    private static TimberbornMaterialProjection Tree(int cell = 1) =>
        new(Pine, [new(new(0, 0, 0), cell)], [TimberbornMaterialPart.Tree("Pine")]);

    private static RetiredDetachmentSimulatorFixture Field() =>
        new(new(1, Terrain.Grid, 0, FireSimParameters.Default, 17, [5, 5, 0], new uint[3],
            [Material, Material, 0], [1, 2, 0], [1, 1, 0], new(0, [new(1, 1), new(2, 1)], []), []));
    private static readonly uint Material = new WildfireMaterialFieldState(WildfireMaterialClass.Tree, 12, 5, 7,
        WildfireAshQuality.Fertile, WildfireContaminationBehavior.None, 6).Pack();

    [Fact]
    public void EmptyStockRestoresTerrainExactlyLikeFullReconciliation()
    {
        using var field = Field();
        var prior = new TimberbornNativeMaterialRegistry(Terrain);
        prior.Reconcile([Logs(), Tree()], []);
        // Recompiling a neighbor does not imply it changed ownership.
        var next = prior.Rebuild(Terrain, [Tree()]);
        var snapshot = field.CaptureSnapshot();
        var local = TimberbornHarvestedTreeMaterial.PlanPickup(prior, next, snapshot, [Oak]);
        var retention = new Dictionary<Guid, OwnedBodyRetention>
        {
            [Oak] = OwnedBodyRetention.RetainedBody, [Pine] = OwnedBodyRetention.RetainedBody
        };
        var full = TimberbornDesiredMaterialReconciliation.Plan(next, retention, field, [Pine], [Oak])!;
        Assert.NotNull(local);
        Assert.Equal(full.Token, local.Token);
        Assert.Equivalent(Assert.Single(full.Requests), Assert.Single(local.Requests), strict: true);
        Assert.Equal(FireSimMaterialHandoffMode.Baseline, local.Requests[0].Mode);
        Assert.Same(prior.CaptureBindings(), next.CaptureBindings());
        Assert.Equal(Oak, prior.ResolveCell(0).Owner?.EntityId);
        Assert.Null(next.ResolveCell(0).Owner);
        Assert.Null(TimberbornHarvestedTreeMaterial.PlanPickup(prior, next, snapshot, []));
        snapshot.SlotIds[0] = 2;
        Assert.Null(TimberbornHarvestedTreeMaterial.PlanPickup(prior, next, snapshot, [Oak]));
    }

    [Fact]
    public void MovesHiddenRevealsAndUnrelatedRemovalsStillNeedTheWholePlan()
    {
        using var field = Field();
        var prior = new TimberbornNativeMaterialRegistry(Terrain);
        prior.Reconcile([Logs(), Tree()], []);
        var snapshot = field.CaptureSnapshot();
        foreach (var next in new[]
        {
            prior.Rebuild(Terrain, [Tree(2)]), prior.Rebuild(Terrain, [Tree(0)]),
            prior.Rebuild(Terrain, [Logs()]), prior.Rebuild(Terrain, []),
            prior.Rebuild(new(Terrain.Grid, []), [Tree()]), prior.Rebuild(Terrain, [Tree(), Logs()])
        })
            Assert.Null(TimberbornHarvestedTreeMaterial.PlanPickup(prior, next, snapshot, [Oak, Pine]));
        prior.Reconcile([Tree(0)], []);
        var reveal = prior.Rebuild(Terrain, [Tree(0)]);
        Assert.Null(TimberbornHarvestedTreeMaterial.PlanPickup(prior, reveal, snapshot, [Oak]));
    }
}
