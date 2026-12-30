using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornOwnedRestoreObservation LiveReading(TimberbornInitialWorldCapture world) =>
        new(world, (_, declarations) => new(declarations, null, false, true, .5f, false, false, false));

    [Fact]
    public void UnchangedMembershipSharesOnlyTheEmptyResultAcrossGrowthAndReplanning()
    {
        using var f = new Fixture();
        var saved = f.Save();
        var material = saved.OwnedMaterial!;
        var history = material.History!;
        var ids = new OwnedHistoryAssociation(history, material.Bindings).Ids;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var world = ObserveBodies([Tree(A, 3, enabled: false), Tree(B, 4)]).CurrentWorld;
        TimberbornOwnedLifecycleObservation Read(float growth) =>
            reader.Capture(new(world, (_, roles) => new(roles, null, false, true, growth, false, false, false)),
                ids, _ => throw new InvalidOperationException());

        var growing = Read(.5f);
        growing.RequireSameMembership(history);
        var unchanged = growing.FindMembershipChanges(history);
        Assert.False(unchanged.Changed);
        Assert.Same(history, TimberbornOwnedMembershipPlan.Build(history, saved.Consequences, growing).History);
        Assert.Equal([A, B], new[] { A, B }.Where(growing.Current.CanActivate));

        var mature = Read(1f);
        Assert.Same(unchanged, mature.FindMembershipChanges(history));
        Assert.Same(history, TimberbornOwnedMembershipPlan.Build(history, saved.Consequences, mature).History);
        Assert.Equal([B], new[] { A, B }.Where(mature.Current.CanActivate));
        mature.RequireSameMembership(history);
    }

    [Fact]
    public void ArrivalsShareOnlyProtectedPositionsAndMissingBodiesStillNeedEvidence()
    {
        using var f = new Fixture([Carrot(B, 4)]);
        var saved = f.Save().OwnedMaterial!;
        var history = saved.History!;
        var ids = new OwnedHistoryAssociation(history, saved.Bindings).Ids;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var world = ObserveBodies([Carrot(C, 5), Carrot(A, 3)]).CurrentWorld;
        TimberbornOwnedLifecycleObservation Read(TimberbornOwnedBodyPresence missing) =>
            reader.Capture(LiveReading(world), ids, id => { Assert.Equal(B, id); return missing; });

        var first = Read(TimberbornOwnedBodyPresence.Absent);
        var changes = first.FindMembershipChanges(history);
        Assert.Equal([0, 1], changes.Arrivals);
        AssertProtected(changes.Arrivals);
        Assert.Equal(B, ids[Assert.Single(changes.Retirements).OwnerIndex]);
        var incomplete = Read(TimberbornOwnedBodyPresence.Live);
        Assert.Throws<NotSupportedException>(() => incomplete.FindMembershipChanges(history));
        var again = Read(TimberbornOwnedBodyPresence.Absent).FindMembershipChanges(history);
        Assert.Same(changes.Arrivals, again.Arrivals);
        Assert.Equal(changes.Retirements, again.Retirements);
    }

    [Fact]
    public void ReplantingUsesCurrentArrivalPositionsAndPriorLiveDamagePositions()
    {
        using var f = new Fixture([Carrot(A, 3), Carrot(C, 5)]);
        f.Native.Live.Remove(A);
        f.Current = ObserveBodies([Carrot(C, 5)]);
        Assert.NotNull(f.LifecycleStep());
        var saved = f.Save().OwnedMaterial!;
        var history = saved.History!;
        var ids = new OwnedHistoryAssociation(history, saved.Bindings).Ids;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var current = LiveReading(ObserveBodies([Carrot(B, 4)]).CurrentWorld);
        var read = reader.Capture(current, ids, _ => TimberbornOwnedBodyPresence.Absent);
        var changes = read.FindMembershipChanges(history);
        Assert.Equal([0], changes.Arrivals);
        var retired = Assert.Single(changes.Retirements);
        Assert.Equal(1, retired.OwnerIndex);
        Assert.Equal(0, retired.DamageIndex);
        Assert.Equal(history.Owners[1].TargetKey.StableId, retired.TargetKey);
        Assert.Throws<NotSupportedException>(() => read.RequireSameMembership(history));
    }

    [Fact]
    public void PresenceTracksTheExactBodyListAndPublishedHistory()
    {
        using var f = new Fixture();
        var saved = f.Save().OwnedMaterial!;
        var history = saved.History!;
        var ids = new OwnedHistoryAssociation(history, saved.Bindings).Ids;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var world = f.Current.CurrentWorld;
        for (int i = 0; i < 4; i++)
        {
            var reading = reader.Capture(LiveReading(world), ids, _ => throw new InvalidOperationException());
            reading.RequireSameMembership(history);
            Assert.False(reading.FindMembershipChanges(history).Changed);
        }
        var complete = LiveReading(world);
        var partial = new TimberbornOwnedRestoreObservation(world, complete.RetainedBodies.Take(1), complete.States.Take(1));
        var restored = reader.Capture(partial, ids, _ => throw new InvalidOperationException());
        Assert.Throws<NotSupportedException>(() => restored.RequireSameMembership(history));

        var other = ObserveBodies([Tree(A, 3), Tree(C, 4)]).CurrentWorld;
        var changed = reader.Capture(LiveReading(other), ids, id =>
        {
            Assert.Equal(B, id);
            return TimberbornOwnedBodyPresence.Absent;
        });
        Assert.Throws<NotSupportedException>(() => changed.RequireSameMembership(history));
        Assert.Equal([1], changed.FindMembershipChanges(history).Arrivals);
    }

    [Fact]
    public void AnUnobservedOwnerIsQueriedOnEveryPassAndCannotChangeEarlierEvidence()
    {
        using var f = new Fixture();
        var saved = f.Save().OwnedMaterial!;
        var ids = new OwnedHistoryAssociation(saved.History!, saved.Bindings).Ids;
        var world = ObserveBodies([Tree(A, 3)]).CurrentWorld;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var calls = new List<Guid>();
        TimberbornOwnedLifecycleObservation Read(TimberbornOwnedBodyPresence state) =>
            reader.Capture(LiveReading(world), ids, id => { calls.Add(id); return state; });
        var absent = Read(TimberbornOwnedBodyPresence.Absent);
        var pending = Read(TimberbornOwnedBodyPresence.Uninitialized);
        var returned = Read(TimberbornOwnedBodyPresence.Live);
        Assert.Throws<ArgumentException>(() => Read((TimberbornOwnedBodyPresence)254));
        Assert.Equal(TimberbornOwnedBodyPresence.Absent, absent.PresenceAt(1, B));
        Assert.Equal(TimberbornOwnedBodyPresence.Uninitialized, pending.PresenceAt(1, B));
        Assert.Throws<NotSupportedException>(() => returned.FindMembershipChanges(saved.History!));
        Assert.True(absent.SameReadings(Read(TimberbornOwnedBodyPresence.Absent)));
        Assert.Equal([B, B, B, B, B], calls);
    }

    [Fact]
    public void AValidatedRetirementCannotCoverReappearanceOrAnOlderHistory()
    {
        using var f = new Fixture();
        f.Step();
        var before = f.Save().OwnedMaterial!.History!;
        f.Native.Live.Remove(A);
        f.Current = ObserveBodies([Tree(B, 4)]);
        Assert.NotNull(f.LifecycleStep());
        var saved = f.Save().OwnedMaterial!;
        var retired = saved.History!;
        var ids = new OwnedHistoryAssociation(retired, saved.Bindings).Ids;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        TimberbornOwnedLifecycleObservation Read(TimberbornOwnedBodyPresence value) =>
            reader.Capture(LiveReading(f.Current.CurrentWorld), ids, id => { Assert.Equal(A, id); return value; });
        Read(TimberbornOwnedBodyPresence.Absent).RequireSameMembership(retired);
        var same = Read(TimberbornOwnedBodyPresence.Absent);
        Assert.False(same.FindMembershipChanges(retired).Changed);
        Assert.Equal(0, Assert.Single(same.FindMembershipChanges(before).Retirements).OwnerIndex);
        same.RequireSameMembership(retired);
        Assert.Throws<NotSupportedException>(() => same.RequireSameMembership(before));
        var returned = Read(TimberbornOwnedBodyPresence.Live);
        Assert.Throws<NotSupportedException>(() => returned.FindMembershipChanges(retired));
        Assert.Throws<NotSupportedException>(() => returned.RequireSameMembership(retired));
        same.RequireSameMembership(retired);
    }

    [Fact]
    public void UnsortedPresenceInputQueriesOnlyOwnersOutsideTheVerifiedWorld()
    {
        var world = ObserveBodies([Tree(A, 3), Tree(C, 4)]).CurrentWorld;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var queries = new List<Guid>();
        var ids = new[] { C, B, A };
        var reading = reader.Capture(LiveReading(world), ids, id =>
        {
            queries.Add(id);
            return TimberbornOwnedBodyPresence.Deleted;
        });
        Assert.Equal([B], queries);
        Array.Clear(ids);
        Assert.Equal(TimberbornOwnedBodyPresence.Live, reading.PresenceAt(0, A));
        Assert.Equal(TimberbornOwnedBodyPresence.Deleted, reading.PresenceAt(1, B));
        Assert.Equal(TimberbornOwnedBodyPresence.Live, reading.PresenceAt(2, C));
    }

    [Fact]
    public void IndependentPresenceUsesTheOriginalInputEvenIfARegistryCallbackChangesIt()
    {
        var current = ObserveBodies([Tree(A, 3), Tree(B, 4)]);
        var ids = new[] { B, A };
        var observed = TimberbornOwnedLifecycleObservation.Capture(current, ids, id =>
        {
            ids[1] = C;
            return id == B ? TimberbornOwnedBodyPresence.Uninitialized : TimberbornOwnedBodyPresence.Live;
        });
        Assert.Equal(TimberbornOwnedBodyPresence.Live, observed.PresenceAt(0, A));
        Assert.Equal(TimberbornOwnedBodyPresence.Uninitialized, observed.PresenceAt(1, B));
        Assert.Throws<ArgumentException>(() =>
            TimberbornOwnedLifecycleObservation.Capture(current, [B, Guid.Empty], _ => TimberbornOwnedBodyPresence.Absent));
    }

    [Fact]
    public void FailedPresenceRefreshCannotPublishPartOfTheNextReading()
    {
        using var f = new Fixture();
        var saved = f.Save().OwnedMaterial!;
        var ids = new OwnedHistoryAssociation(saved.History!, saved.Bindings).Ids;
        var world = ObserveBodies([]).CurrentWorld;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var original = reader.Capture(LiveReading(world), ids, _ => TimberbornOwnedBodyPresence.Absent);
        Assert.Throws<InvalidOperationException>(() => reader.Capture(LiveReading(world), ids, id =>
            id == A ? TimberbornOwnedBodyPresence.Live : throw new InvalidOperationException()));
        Assert.Throws<ArgumentException>(() => reader.Capture(LiveReading(world), ids, id =>
            id == A ? TimberbornOwnedBodyPresence.Live : (TimberbornOwnedBodyPresence)(-1)));
        var later = reader.Capture(LiveReading(world), ids, _ => TimberbornOwnedBodyPresence.Absent);
        Assert.True(original.SameReadings(later));
        Assert.Equal(TimberbornOwnedBodyPresence.Absent, original.PresenceAt(0, A));
        Assert.Equal(TimberbornOwnedBodyPresence.Absent, original.PresenceAt(1, B));
    }

    [Fact]
    public void ForeignMutableIdsNeverStandInForPublishedHistory()
    {
        var ids = new[] { A, B };
        var world = ObserveBodies([Tree(A, 3), Tree(B, 4)]).CurrentWorld;
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var original = reader.Capture(LiveReading(world), ids, _ => throw new InvalidOperationException());
        ids[1] = C;
        var changed = reader.Capture(LiveReading(world), ids, _ => TimberbornOwnedBodyPresence.Absent);
        Assert.Equal(TimberbornOwnedBodyPresence.Absent, changed.PresenceAt(1, C));
        Assert.Equal(TimberbornOwnedBodyPresence.Live, original.PresenceAt(1, B));
    }
}
