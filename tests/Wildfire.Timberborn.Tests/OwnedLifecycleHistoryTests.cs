using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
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
    public void RepeatedPartialYieldReceiptsInvalidateHistoryEvenWithTheSamePresentation()
    {
        var f = new F();
        f.Native.TreeYieldReceipt = 1;
        var id = f.Registrations[0].EntityId;
        for (uint tick = 1; tick <= 4; tick++)
        {
            f.Consumer.Consume(tick, [f.Delta(id, 15)]);
            var history = f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
            Assert.Equal((int)tick, history.Natural.Single(n => n.EntityId == id).AppliedYieldLoss);
            Assert.Equivalent(f.Consumer.CaptureHistory(), history, strict: true);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void NaturalWetnessChangesReuseProgressUntilYieldOrPresentationChanges(int index)
    {
        var f = new F();
        var id = f.Registrations[index].EntityId;
        TimberbornOwnedConsequenceSnapshot Read() =>
            f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        var before = Read();
        var evaporation = f.Delta(id, 0) with
        {
            OldCell = PackedCell.Pack(15, 0, 3, 2, 0, 0),
            NewCell = PackedCell.Pack(15, 0, 3, 1, 0, 0)
        };
        f.Consumer.Consume(1, [evaporation]);
        Assert.Same(before, Read());
        Assert.Equivalent(before, f.Consumer.CaptureHistory(), strict: true);
        f.Consumer.Consume(2, [f.Delta(id, 15)]);
        var after = Read();
        Assert.NotSame(before, after);
        Assert.Equivalent(after, f.Consumer.CaptureHistory(), strict: true);
    }

    [Fact]
    public void OutstandingCreditCanBeReusedUntilMoreFuelIsSpent()
    {
        var f = new F();
        var stock = f.Registrations[2].EntityId;
        TimberbornOwnedConsequenceSnapshot Read() =>
            f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        f.Consumer.Consume(1, [f.Delta(stock, 1)]);
        var before = Read();
        Assert.Single(before.StorageCredits);
        Assert.Same(before, Read());
        f.Consumer.Consume(2, [f.Delta(stock, 1)]);
        var after = Read();
        Assert.NotSame(before, after);
        Assert.Single(before.StorageCredits);
        Assert.Equivalent(f.Consumer.CaptureHistory().StorageCredits, after.StorageCredits, strict: true);
        Assert.Same(after, Read());
    }

    [Fact]
    public void AnUnavailableWarehouseChangesDamageWithoutRewritingHistory()
    {
        var f = new F();
        var stock = f.Registrations[2].EntityId;
        f.Native.InventoryAvailable.Remove(stock);
        var history = f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        var owner = history.Owners.Single(item => item.EntityId == stock);
        f.Consumer.Consume(2, [f.Delta(stock, 4)]);
        Assert.True(f.Damage.States[owner.TargetKey].DamageTaken > 0);
        Assert.Same(history, f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture));
        Assert.Equivalent(history, f.Consumer.CaptureHistory(), strict: true);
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

    [Theory]
    [InlineData(0, false, OwnedPresentationResult.Applied)]
    [InlineData(1, true, OwnedPresentationResult.AlreadySatisfied)]
    [InlineData(0, true, OwnedPresentationResult.Unavailable)]
    [InlineData(1, false, OwnedPresentationResult.NotLive)]
    public void ReplayingUnchangedVisualsKeepsTheVerifiedPlanningHistory(int index, bool leftover, OwnedPresentationResult receipt)
    {
        var f = new F();
        var before = f.Consumer.CaptureHistory();
        var id = f.Registrations[index].EntityId;
        var desired = leftover ? OwnedCharredPresentation.BurnedLeftover : OwnedCharredPresentation.BurnedBody;
        var rows = before.Natural.Select(p => p.EntityId == id
            ? new OwnedNaturalProgress(id, 1, false, true, leftover, desired) : p);
        var history = new TimberbornOwnedConsequenceSnapshot(before.Owners, rows, [], before.NativeDefinitions);
        var consumer = f.Guard.CaptureAtRest(() => TimberbornOwnedDeltaConsumer.CreateFromHistory(
            f.Registry, f.Damage, f.Effects, f.Guard, history));

        Assert.Equal(receipt, Assert.Single(consumer.RehydratePresentation(new Replay(receipt))));
        Assert.Same(history, f.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture));
        Assert.Equivalent(history.Natural, consumer.CaptureHistory().Natural, strict: true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedOrNormalizingReplayDropsThePlan(bool invalidReceipt)
    {
        var f = new F();
        var before = f.Consumer.CaptureHistory();
        // A legacy visual may request a leftover without a matching physical receipt.
        var rows = before.Natural.Select(p => new OwnedNaturalProgress(p.EntityId, 0, false, false, false,
            OwnedCharredPresentation.BurnedLeftover));
        var history = new TimberbornOwnedConsequenceSnapshot(before.Owners, rows, [], before.NativeDefinitions);
        var consumer = f.Guard.CaptureAtRest(() => TimberbornOwnedDeltaConsumer.CreateFromHistory(
            f.Registry, f.Damage, f.Effects, f.Guard, history));

        if (invalidReceipt)
            Assert.Throws<InvalidOperationException>(() => consumer.RehydratePresentation(new Replay((OwnedPresentationResult)99)));
        else
            consumer.RehydratePresentation(new Replay(OwnedPresentationResult.Applied));

        var plan = f.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture);
        Assert.NotSame(history, plan);
        Assert.Equivalent(consumer.CaptureHistory().Natural, plan.Natural, strict: true);
        Assert.All(plan.Natural, row => Assert.Equal(invalidReceipt
            ? OwnedCharredPresentation.BurnedLeftover : OwnedCharredPresentation.BurnedBody, row.DesiredPresentation));
    }

    [Fact]
    public void PresentationChecksEveryRetainedOwnerBeforeAnyReplay()
    {
        var f = new F();
        var tree = f.Registrations[0].EntityId;
        f.Consumer.Consume(1, [f.Delta(tree, 15)]);
        var history = f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        var replay = new Replay(OwnedPresentationResult.AlreadySatisfied);
        var warehouse = f.Registrations[2].EntityId;

        f.Native.Live.Remove(warehouse);
        Assert.Throws<InvalidOperationException>(() => f.Consumer.RehydratePresentation(replay));
        Assert.Empty(replay.Calls);

        f.Native.Live.Add(warehouse);
        Assert.Single(f.Consumer.RehydratePresentation(replay));
        Assert.Equal(tree, Assert.Single(replay.Calls));
        Assert.Equivalent(history.Natural, f.Consumer.CaptureHistory().Natural, strict: true);
    }

    [Fact]
    public void PresentationRejectsMissingDamageEvenWithAPreviouslyVerifiedPlan()
    {
        var f = new F();
        f.Consumer.Consume(1, [f.Delta(f.Registrations[0].EntityId, 15)]);
        var history = f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        var replay = new Replay(OwnedPresentationResult.Applied);
        Assert.True(f.Damage.RemoveTarget(history.Owners[0].TargetKey));
        Assert.Throws<InvalidOperationException>(() => f.Consumer.RehydratePresentation(replay));
        Assert.Empty(replay.Calls);
    }

    private sealed class Replay(OwnedPresentationResult receipt) : ITimberbornOwnedPresentationApi
    {
        internal List<Guid> Calls { get; } = [];

        public OwnedPresentationResult Rehydrate(Guid id, NativeBurnTargetFamily family, OwnedCharredPresentation desired)
        {
            Calls.Add(id);
            return receipt;
        }
    }

    [Theory]
    [InlineData(0, OwnedCharredPresentation.None)]
    [InlineData(1, OwnedCharredPresentation.BurnedBody)]
    [InlineData(1, OwnedCharredPresentation.BurnedLeftover)]
    public void RestoredPlansNormalizeOnlyOlderLeftoverPresentations(int index, OwnedCharredPresentation presentation)
    {
        var f = new F();
        var original = f.Consumer.CaptureHistory();
        var id = f.Registrations[index].EntityId;
        var natural = original.Natural.Select(p => p.EntityId == id
            ? new OwnedNaturalProgress(id, 1, true, true, true, presentation) : p);
        var history = new TimberbornOwnedConsequenceSnapshot(original.Owners, natural, [], original.NativeDefinitions);
        var restored = f.Guard.CaptureAtRest(() => TimberbornOwnedDeltaConsumer.CreateFromHistory(
            f.Registry, f.Damage, f.Effects, f.Guard, history));
        var plan = f.Guard.CaptureAtRest(restored.CopyStagedHistoryDuringCapture);

        if (presentation == OwnedCharredPresentation.BurnedLeftover) Assert.Same(history, plan);
        else Assert.NotSame(history, plan);
        var progress = plan.Natural.Single(p => p.EntityId == id);
        Assert.Equal(OwnedCharredPresentation.BurnedLeftover, progress.DesiredPresentation);
        Assert.Equal(1, progress.AppliedYieldLoss);
        Assert.True(progress.DryRequestSatisfied && progress.DeathRequestSatisfied && progress.LeftoverRequestSatisfied);
        Assert.Equal(presentation, history.Natural.Single(p => p.EntityId == id).DesiredPresentation);
        Assert.Equivalent(restored.CaptureHistory(), plan, strict: true);
    }

    [Fact]
    public void StagedHistoryAlwaysChecksPresenceEvenOnAnExactAccountingMatch()
    {
        var f = new F();
        var consumer = f.Consumer;
        var history = f.Guard.CaptureAtRest(consumer.CopyHistoryForLifecycleDuringCapture);
        TimberbornOwnedConsequenceSnapshot Read() =>
            f.Guard.CaptureAtRest(consumer.CopyStagedHistoryDuringCapture);
        Assert.Same(history, Read());
        Assert.NotSame(history, consumer.CaptureHistory());
        var tree = f.Registrations[0].EntityId;
        f.Native.Live.Remove(tree);
        Assert.Throws<InvalidOperationException>(() => Read());
        Assert.True(consumer.RetireNativeOwner(tree));
        var retired = Read();
        Assert.NotSame(history, retired);
        Assert.Same(retired, Read());
        f.Native.Live.Add(tree);
        Assert.Throws<InvalidOperationException>(() => Read());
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
        var planned = old.Retention;
        f.Native.Live.Remove(tree);
        Assert.True(f.Consumer.RetireNativeOwner(tree));
        var current = f.Guard.CaptureAtRest(f.Consumer.CopyHistoryForLifecycleDuringCapture);
        Assert.Equal(OwnedBodyRetention.RetainedBody, old.Owners.Single(o => o.EntityId == tree).Retention);
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, current.Owners.Single(o => o.EntityId == tree).Retention);
        Assert.Equal(OwnedBodyRetention.RetainedBody, planned.Single(row => row.Key == tree).Value);
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, current.Retention.Single(row => row.Key == tree).Value);
        Assert.Equivalent(old.Natural, current.Natural, strict: true);
    }

    [Fact]
    public void HarvestedStockCanShareTheFormerTreeGroundCell()
    {
        var ground = new TimberbornCellCoordinates(0, 0, 0);
        var top = new TimberbornCellCoordinates(0, 0, 1);
        Assert.True(OwnedHistoryAssociation.SameFootprint(
            [new(ground, 1), new(top, 2), new(ground, 3, 1)], [ground, top]));
        Assert.True(OwnedHistoryAssociation.SameFootprint([new(top, 1), new(ground, 2)], [ground, top]));
        Assert.False(OwnedHistoryAssociation.SameFootprint([new(ground, 1), new(ground, 2, 1)], [ground, top]));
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
