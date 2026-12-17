using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Fact]
    public void InterleavedArrivalAndRetirementKeepEligibilityLiveForUnchangedBodies()
    {
        var seedling = Tree(B, 4, enabled: false);
        var old = ObserveBodies([Tree(A, 3), seedling]).CurrentWorld;
        var next = ObserveBodies([seedling, Tree(C, 5)]).CurrentWorld;
        TimberbornOwnedRestoreObservation Read(TimberbornInitialWorldCapture world, float growth) =>
            new(world, (_, roles) => new(roles, null, false, true, growth, false, false, false));
        var previous = Read(old, .5f);
        Assert.Equal([A, B], previous.CaptureFreshEligibleOwners());
        var current = Read(next, 1f);
        current.RequireSupportedCurrentWorld(previous);
        Assert.Equal([C], current.CaptureFreshEligibleOwners());
        Assert.Equal([A, B], previous.CaptureFreshEligibleOwners());
    }

    [Theory]
    [InlineData("death")]
    [InlineData("arrival")]
    [InlineData("exclusion")]
    [InlineData("declaration")]
    [InlineData("domain")]
    public void AValidatedNeighborCannotHideUnsupportedMaterial(string change)
    {
        var pine = Tree(B, 4);
        var world = ObserveBodies([pine]).CurrentWorld;
        var previous = new TimberbornOwnedRestoreObservation(world,
            (_, roles) => new(roles, null, false, true, .5f, false, false, false));
        previous.RequireSupportedCurrentWorld();
        var next = ObserveBodies([Tree(A, 3), pine], excluded: change == "exclusion"
            ? [new(C, "Pine", TimberbornInitialCaptureExclusion.Deleted)] : []).CurrentWorld;
        if (change == "declaration")
            next = new(Grid, next.Bodies, [], [], next.Environment, new([new(A, []),
                new(B, [new(TimberbornNativeInventoryRole.Stockpile, "Logs")])]));
        if (change == "domain") next = next.WithEnvironment(new(Grid, [], [], []));
        var current = new TimberbornOwnedRestoreObservation(next, (body, roles) =>
        {
            bool dead = change == "death" && body.EntityId == B || change == "arrival" && body.EntityId == A;
            return new(roles, null, dead, !dead, .5f, false, false, false);
        });
        Assert.Throws<NotSupportedException>(() => current.RequireSupportedCurrentWorld(previous));
        Assert.Throws<NotSupportedException>(current.RequireSupportedCurrentWorld);
    }
}
