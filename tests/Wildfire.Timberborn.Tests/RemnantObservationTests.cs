using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(128)]
    public void RemnantsResolveAcrossNaturalAndNonNaturalHistoryGaps(int retiredBuildings)
    {
        using var f = new Fixture([Tree(A, 3)]);
        var profile = Assert.Single(f.Save().OwnedMaterial!.History!.Owners).Profile!;
        static Guid Id(int i) => new(i, 0, 0, new byte[8]);
        static OwnedConsequenceOwner Retired(int i, NativeBurnTargetFamily family) =>
            new(Id(i), family, OwnedBodyRetention.RetiredNativeOwner, null);
        OwnedConsequenceOwner TreeOwner(int i) =>
            new(Id(i), NativeBurnTargetFamily.Tree, OwnedBodyRetention.RetainedBody, profile);

        var last = 5 + retiredBuildings;
        OwnedConsequenceOwner[] owners =
        [
            TreeOwner(last), Retired(4, NativeBurnTargetFamily.Tree), Retired(3, NativeBurnTargetFamily.Stockpile),
            Retired(2, NativeBurnTargetFamily.Crop), TreeOwner(1),
            .. Enumerable.Range(5, retiredBuildings).Select(i => Retired(i, NativeBurnTargetFamily.Structure))
        ];
        var history = new TimberbornOwnedConsequenceSnapshot(owners,
            [new(Id(last), 2, false, true, true, OwnedCharredPresentation.BurnedLeftover),
             new(Id(4), 0, false, false, false, OwnedCharredPresentation.None),
             new(Id(2), 0, false, false, false, OwnedCharredPresentation.None),
             new(Id(1), 0, false, false, false, OwnedCharredPresentation.None)], []);

        HashSet<Guid> Check(int second)
        {
            var world = ObserveBodies([Tree(Id(second), 4, false), Tree(Id(1), 3, false)]).CurrentWorld;
            var observed = new TimberbornOwnedRestoreObservation(world, (_, roles) =>
                new(roles, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, null, false, true, false));
            return TimberbornOwnedRemnantValidation.CaptureDetachedHarvests(observed, history, (owner, body) =>
            {
                Assert.Equal((last - 1, 1), (owner, body));
                return profile.Capacity;
            });
        }

        Assert.Equal(Id(1), Assert.Single(Check(last)));
        foreach (int invalid in new[] { 2, 3, 4, last + 1 })
            Assert.Throws<NotSupportedException>(() => Check(invalid));
    }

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
    public void StagedRebuildPublishesOnlyTheOriginalReadingsInVerifiedOrder()
    {
        var world = ObserveBodies([Tree(C, 5), Tree(A, 3), Tree(B, 4)]).CurrentWorld;
        var live = new TimberbornOwnedRestoreObservation(world, (body, roles) => body.EntityId == B
            ? new(roles, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, null, false, true, false)
            : new(roles, null, false, true, null, false, false, false));

        var source = live.States.ToArray();
        int sampled = 0;
        var staged = new TimberbornOwnedRestoreObservation.StagedReadings(source.Length, i =>
        {
            Assert.Equal(sampled++, i);
            return source[i];
        });
        Array.Reverse(source);
        int paired = 0;
        var rebuilt = staged.Pair(world, (i, body, roles) =>
        {
            Assert.Equal(paired++, i);
            Assert.Same(world.Bodies[i], body);
            Assert.Same(live.InventoryDeclarations.Rows[i], roles);
        });
        Assert.Equal(3, sampled);
        Assert.Equal(3, paired);
        Assert.True(rebuilt.SameReadings(live));
        Assert.True(rebuilt.SharesRemnants(live));
        Assert.Same(rebuilt.States, ((System.Collections.ICollection)rebuilt.States).SyncRoot);
        Assert.Throws<InvalidOperationException>(() => staged.Pair(world, (_, _, _) => throw new InvalidOperationException()));
    }

    [Fact]
    public void StagedRebuildRejectsWrongCountOrderOrEquivalentButUnverifiedDeclarations()
    {
        var world = ObserveBodies([Tree(A, 3), Tree(B, 4)]).CurrentWorld;
        var live = new TimberbornOwnedRestoreObservation(world, (_, roles) =>
            new(roles, null, false, true, null, false, false, false));
        Reject(new(1, i => live.States[i]));
        Reject(new(2, i => live.States[1 - i]));
        Reject(new(2, i => new(world.Bodies[i].EntityId, null, false, true, live.States[i].Inventories)));

        void Reject(TimberbornOwnedRestoreObservation.StagedReadings staged) =>
            Assert.Throws<InvalidOperationException>(() => staged.Pair(world, static (_, _, _) => { }));
    }

    [Fact]
    public void MatchingLayoutSharesOnlyTheRemnantPositionsEvenWhenStockEvidenceIsNew()
    {
        var world = ObserveBodies([Tree(A, 3), Tree(B, 4)]).CurrentWorld;
        TimberbornOwnedRestoreObservation Read() => new(world, (body, roles) => body.EntityId == A
            ? new(roles, TimberbornInitialCaptureExclusion.TreeLeftover, true, true, null, false, true, false)
            : new(roles, null, false, true, null, false, false, false));

        var previous = Read();
        Assert.Equal([0], previous.RemnantSlots.ToArray());
        var next = Read();
        Assert.Equal(MaterialLayoutChange.None, previous.CompareLayout(next, new()));
        Assert.True(previous.RemnantSlots == next.RemnantSlots);
        Assert.False(previous.SharesRemnants(next));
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
        Assert.Equal([0], first.RemnantSlots.ToArray());
        Assert.Equal(MaterialLayoutChange.Lifecycle, first.CompareLayout(last, new()));
        Assert.Equal([2], last.RemnantSlots.ToArray());
        Assert.False(first.SharesRemnants(last));
        Assert.False(last.SharesRemnants(first));
    }
}
