using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Fact]
    public void BothObservationPathsCheckEveryRemnantInCanonicalOwnerOrder()
    {
        var world = ObserveBodies([Tree(C, 5, false), Tree(A, 3, false), Tree(B, 4)]).CurrentWorld;
        var live = new TimberbornOwnedRestoreObservation(world, (body, roles) =>
        {
            bool stump = body.EntityId != B;
            return new(roles, stump ? TimberbornInitialCaptureExclusion.TreeLeftover : null,
                stump, true, null, false, stump, false);
        });
        var restored = new TimberbornOwnedRestoreObservation(world, live.RetainedBodies.Reverse(), live.States.Reverse());
        Assert.Equal([0, 2], live.RemnantSlots.ToArray());
        Assert.Equal([0, 2], restored.RemnantSlots.ToArray());
        Assert.True(live.SharesRemnants(restored));
        Assert.True(restored.SharesRemnants(live));

        foreach (var id in new[] { A, B, C })
        {
            var changed = live.States.Select(state => state.EntityId == id
                ? new TimberbornRetainedBodyObservation(id, state.Exclusion, state.IsDead, true, state.Inventories,
                    supportsEmptyTreeRemnant: state.SupportsEmptyTreeRemnant)
                : state);
            var next = new TimberbornOwnedRestoreObservation(world, live.RetainedBodies, changed);
            Assert.Equal(id == B, live.SharesRemnants(next));
            Assert.Equal(id == B, next.SharesRemnants(restored));
        }
    }

    [Fact]
    public void MovingTheOnlyRemnantToAnotherOwnerInvalidatesReuse()
    {
        var world = ObserveBodies([Tree(A, 3), Tree(B, 4), Tree(C, 5)]).CurrentWorld;
        TimberbornOwnedRestoreObservation Read(Guid stump) => new(world, (body, roles) =>
            body.EntityId == stump
                ? new(roles, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, null, false, true, false)
                : new(roles, null, false, true, null, false, false, false));

        var first = Read(A);
        var last = Read(C);
        Assert.False(first.SharesRemnants(last));
        Assert.False(last.SharesRemnants(first));
        Assert.Equal(MaterialLayoutChange.Lifecycle, first.CompareLayout(last, new()));
    }
}
