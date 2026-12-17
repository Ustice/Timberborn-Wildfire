using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornOwnedRestoreObservation LiveReading(TimberbornInitialWorldCapture world) =>
        new(world, (_, declarations) => new(declarations, null, false, true, .5f, false, false, false));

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
