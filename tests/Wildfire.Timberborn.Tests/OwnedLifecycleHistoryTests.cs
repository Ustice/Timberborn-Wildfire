using Wildfire.Timberborn.Persistence;
using F = Wildfire.Timberborn.Tests.OwnedConsequenceBatchTests.Fixture;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedLifecycleHistoryTests
{
    [Fact]
    public void QuietStepsKeepHistoryButRealDeliveryInvalidatesIt()
    {
        var fixture = new F();
        var consumer = fixture.Consumer;
        var first = fixture.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture);
        consumer.Consume(1, []);
        Assert.Same(first, fixture.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture));

        var warehouse = fixture.Registrations[2].EntityId;
        consumer.Consume(2, [fixture.Delta(warehouse, 1)]);
        var next = fixture.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture);
        Assert.NotSame(first, next);
        Assert.Empty(first.StorageCredits);
        Assert.Equal(warehouse, Assert.Single(next.StorageCredits).EntityId);
        Assert.Equal(warehouse, Assert.Single(consumer.CaptureHistory().StorageCredits).EntityId);
    }

    [Fact]
    public void PlanningCacheNeverHidesMissingDamageOrBypassesSavePresenceChecks()
    {
        var fixture = new F();
        var consumer = fixture.Consumer;
        var first = fixture.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture);
        var owner = first.Owners[0];
        fixture.Native.Live.Remove(owner.EntityId);
        Assert.Same(first, fixture.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture));
        Assert.Throws<InvalidOperationException>(() => consumer.CaptureHistory());
        Assert.True(fixture.Damage.RemoveTarget(owner.TargetKey));
        Assert.Throws<InvalidOperationException>(() => fixture.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture));
    }

    [Fact]
    public void RetiringATreeRebuildsHistoryAndPreservesItsPast()
    {
        var f = new F();
        var tree = f.Registrations[0].EntityId;
        var before = f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        f.Consumer.Consume(1, [f.Delta(tree, 15)]);
        var old = f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        Assert.Equal(OwnedCharredPresentation.None, before.Natural.Single(n => n.EntityId == tree).DesiredPresentation);
        Assert.NotEqual(OwnedCharredPresentation.None, old.Natural.Single(n => n.EntityId == tree).DesiredPresentation);
        f.Native.Live.Remove(tree);
        Assert.True(f.Consumer.RetireNativeOwner(tree));
        var current = f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        Assert.Equal(OwnedBodyRetention.RetainedBody, old.Owners.Single(o => o.EntityId == tree).Retention);
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, current.Owners.Single(o => o.EntityId == tree).Retention);
        Assert.Equivalent(old.Natural, current.Natural, strict: true);
    }

    [Fact]
    public void RepeatedValidationChecksTheCurrentDamageAndRecoversAfterBadInput()
    {
        var snapshot = OwnedWorldSessionTests.Snapshot(new F());
        var owned = snapshot.OwnedMaterial!;
        var simulation = owned.CaptureSimulation();
        var history = owned.History!;
        var association = new OwnedHistoryAssociation(history, owned.Bindings);
        Assert.True(association.Matches(history, owned.Bindings));
        Assert.False(association.Matches(history, owned.Bindings with { }));
        association.Validate(simulation, snapshot.Consequences);
        var states = snapshot.Consequences.BurnDamageStates.ToArray();
        states[0] = states[0] with { LastDamagedTick = simulation.Tick + 1 };
        Assert.Throws<ArgumentException>(() => association.Validate(simulation, new(states)));
        states[0] = states[1];
        Assert.Throws<ArgumentException>(() => association.Validate(simulation, new(states)));
        association.Validate(simulation, snapshot.Consequences);
    }
}
