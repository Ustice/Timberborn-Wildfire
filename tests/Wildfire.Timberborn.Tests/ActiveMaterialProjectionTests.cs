using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class ActiveMaterialProjectionTests
{
    private static readonly FireGrid Grid = new(12, 12, 4);
    private static readonly Guid TreeId = Guid.Parse("00000000-0000-0000-0000-000000000011");

    [Fact]
    public void RebuildOwnsItsActiveRowsEvenWhenTheCallerReusesAnOrderedArray()
    {
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        var pine = Pine(10);
        var rows = new[] { pine };
        var planted = source.Rebuild(source.Baseline, rows);
        rows[0] = Pine(11);

        var moved = planted.Rebuild(planted.Baseline, rows);

        Assert.Null(moved.ResolveCell(10).Owner);
        Assert.Equal(planted.ResolveCell(10).Owner, moved.ResolveCell(11).Owner);
        Assert.Equal(TreeId, planted.ResolveCell(10).Owner!.Value.EntityId);
        Assert.Same(planted.CaptureBindings(), moved.CaptureBindings());
    }

    [Fact]
    public void ReconcileRetiresOnlyTheCurrentProjectionEvenAfterACompleteRebuild()
    {
        var source = new TimberbornNativeMaterialRegistry(Grid, []);
        var pine = Pine(10);
        var planted = source.Rebuild(source.Baseline, [pine]);
        var original = planted.ResolveCell(10).Owner;
        planted.Reconcile([], [TreeId]);

        var revived = planted.Rebuild(planted.Baseline, [pine]);

        Assert.Null(planted.ResolveCell(10).Owner);
        Assert.Equal(TreeId, revived.ResolveCell(10).Owner!.Value.EntityId);
        Assert.Equal(original, revived.ResolveCell(10).Owner);
    }

    private static TimberbornMaterialProjection Pine(int cell) =>
        new(TreeId, [new(new(0, 0, 0), cell)], [TimberbornMaterialPart.Tree("Pine")]);
}
