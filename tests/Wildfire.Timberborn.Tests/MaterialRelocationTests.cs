using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class MaterialRelocationTests
{
    [Fact]
    public void RotatingThreeOwnersDoesNotReindexTheUnchangedSettlement()
    {
        const int count = 2048;
        var grid = new FireGrid(count, 1, 1);
        var registry = new TimberbornNativeMaterialRegistry(grid, []);
        var ids = Enumerable.Range(1, count).Select(i => new Guid(i, 0, 0, new byte[8])).ToArray();
        var owners = ids.ToDictionary(id => id, _ => OwnedBodyRetention.RetainedBody);
        var trees = ids.Select((id, i) => Tree(id, i)).ToArray();
        registry.Reconcile(trees, []);
        var targets = ids.Select(registry.TargetIdFor).ToArray();
        uint wood = new WildfireMaterialFieldState(WildfireMaterialClass.Tree, 12, 0, 0,
            WildfireAshQuality.Fertile, WildfireContaminationBehavior.None).Pack();
        using var simulator = new RetiredDetachmentSimulatorFixture(new(1, grid, 0, FireSimParameters.Default, 17,
            Enumerable.Range(0, count).Select(i => (ushort)(i % 12)).ToArray(), new uint[count],
            Enumerable.Repeat(wood, count).ToArray(), targets, Enumerable.Repeat(1u, count).ToArray(),
            new(0, targets.Select(t => new FireSimMaterialIdentity(t, 1)).ToArray(), []), []));
        var snapshot = simulator.CaptureSnapshot();
        var planner = new TimberbornDesiredMaterialReconciliation();
        FireSimMaterialHandoffBatch? Plan() => planner.PlanCaptured(registry, owners, simulator, snapshot, [], []);
        long Measure()
        {
            Plan();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Plan();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.Null(Plan());
        long unchanged = Measure();
        trees[0] = Tree(ids[0], 513);
        trees[513] = Tree(ids[513], count - 1);
        trees[^1] = Tree(ids[^1], 0);
        registry.Reconcile(trees, []);
        var batch = Plan()!;
        Assert.Equal([0, 513, count - 1], batch.Requests.Select(r => r.CellIndex));
        Assert.Equal([count - 1, 0, 513], batch.Requests.Select(r => r.SourceCellIndex));
        long extra = Measure() - unchanged;
        Assert.True(extra < 16384, $"Three moves added {extra} bytes to a warmed plan.");

        Assert.NotNull(simulator.TryHandoffMaterial(batch, receipt => Assert.True(receipt.Accepted)));
        var after = simulator.CaptureSnapshot();
        foreach (var request in batch.Requests)
        {
            Assert.Equal(snapshot.TargetIds[request.SourceCellIndex], after.TargetIds[request.CellIndex]);
            Assert.Equal(snapshot.Cells[request.SourceCellIndex], after.Cells[request.CellIndex]);
        }
        Assert.Empty(after.MaterialAuthority.Archives);
        Assert.Null(TimberbornDesiredMaterialReconciliation.Plan(registry, owners, simulator, []));
    }

    private static TimberbornMaterialProjection Tree(Guid id, int cell) =>
        new(id, [new(new(0, 0, 0), cell)], [TimberbornMaterialPart.Tree("Pine")]);
}
