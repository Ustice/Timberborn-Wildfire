using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Fact]
    public void NativeProjectionPreservesTheCheckedPairAfterInsertionAndReusesNeitherInputArray()
    {
        var earlier = ObserveBodies([Tree(A, 3), Tree(C, 5)]).CurrentWorld;
        var expected = ObserveBodies([Tree(C, 5), Tree(A, 3), Tree(B, 4)]).CurrentWorld;
        var rows = earlier.Bodies.Zip(earlier.InventoryDeclarations!.Bodies).ToList();
        var middle = (Tree(B, 4), new TimberbornBodyInventoryDeclarations(B, []));
        rows.Insert(1, middle);
        var checks = rows.ToArray();
        var actual = TimberbornInitialWorldCapture.FromOrdered(checks, row => row.First, row => row.Second,
            [], [], earlier.Environment);
        checks[1] = checks[0];

        Assert.True(expected.SameReadings(actual));
        Assert.Same(middle.Item1, actual.Bodies[1]);
        Assert.Same(middle.Item2, actual.InventoryDeclarations!.Bodies[1]);
        Assert.Equal([A, C], earlier.Bodies.Select(body => body.EntityId));
    }

    [Fact]
    public void OrderedCaptureRejectsShiftedRolesDuplicateOwnersAndInvalidPlacement()
    {
        var environment = ObserveBodies([Tree(A, 3)]).CurrentWorld.Environment;
        var first = (Tree(A, 3), new TimberbornBodyInventoryDeclarations(A, []));
        var next = (Tree(B, 4), new TimberbornBodyInventoryDeclarations(B, []));
        TimberbornInitialWorldCapture Read(params (TimberbornInitialMaterialBody Body, TimberbornBodyInventoryDeclarations Roles)[] rows)
            => TimberbornInitialWorldCapture.FromOrdered(rows, row => row.Body, row => row.Roles, [], [], environment);

        Assert.Throws<ArgumentException>(() => Read(next, first));
        Assert.Throws<ArgumentException>(() => Read(first, first));
        Assert.Throws<ArgumentException>(() => Read((first.Item1, next.Item2)));
        Assert.Throws<ArgumentException>(() => Read((next.Item1, first.Item2), (first.Item1, next.Item2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Read((Tree(A, Grid.CellCount), first.Item2)));
        Assert.Throws<ArgumentException>(() => TimberbornInitialWorldCapture.FromOrdered(new[] { first },
            row => row.Item1, row => row.Item2, [new(A, "Pine", TimberbornInitialCaptureExclusion.Deleted)], [], environment));
    }

    [Fact]
    public void IndependentCaptureRejectsDuplicateOwnersAfterSorting()
    {
        var environment = ObserveBodies([Tree(A, 3)]).CurrentWorld.Environment;
        Assert.Throws<ArgumentException>(() => new TimberbornInitialWorldCapture(Grid,
            [Tree(C, 5), Tree(A, 3), Tree(C, 4)], [], [], environment));
    }

    [Fact]
    public void WaterCannotShareAnOwnerWithAnotherSourceAnExclusionOrMaterial()
    {
        var world = ObserveBodies([Tree(A, 3)]).CurrentWorld;
        var rows = world.Bodies.Zip(world.InventoryDeclarations!.Bodies).ToArray();
        var source = new TimberbornInitialWaterSource(B, "WaterSource", false, [new(new(0, 0, 0), 0)]);
        var excluded = new TimberbornInitialExcludedEntity(B, "Pine", TimberbornInitialCaptureExclusion.Deleted);
        var conflict = new TimberbornInitialWaterSource(A, "WaterSource", false, source.Footprint);
        TimberbornInitialWorldCapture Read(TimberbornInitialExcludedEntity[] omissions, params TimberbornInitialWaterSource[] water)
            => TimberbornInitialWorldCapture.FromOrdered(rows, r => r.First, r => r.Second, omissions, water, world.Environment);

        Assert.Same(source, Assert.Single(Read([], source).WaterSources));
        Assert.Throws<ArgumentException>(() => Read([], source, source));
        Assert.Throws<ArgumentException>(() => Read([excluded], source));
        Assert.Throws<ArgumentException>(() => Read([], conflict));
    }
}
