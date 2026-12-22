using Wildfire.Core;
using Wildfire.Timberborn.Alerts;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedDeltaPresentationTests
{
    [Fact]
    public void CompletedOwnedResultsReachFeedbackWithoutCallingAnyLegacyBodySink()
    {
        var sinks = new Sinks();
        var consumer = Create(sinks);
        var summary = consumer.ConsumeOwned(Delivery(7));
        Assert.Equal(1, sinks.Visuals); Assert.Equal(1, sinks.Alerts); Assert.Equal(1, sinks.Debug);
        Assert.Equal(3, summary.BurnDamageTotalDamageApplied);
        Assert.Equal(1, summary.BurnDamageAppliedTargetCount);
        Assert.Equal(2, summary.TreeBurnYieldLost);
        Assert.Equal(4, summary.StoredGoodBurnDestroyedItemCount);
        Assert.Equal(0, summary.GameplayConsequenceCount);
        Assert.Equal(0, summary.BuildingBurnoutAppliedConsequenceCount);
        Assert.Equal(7u, consumer.LastPositiveBurnDamageAppliedTick);
        Assert.Equal(3, consumer.LastPositiveBurnDamageTotalDamageApplied);
    }

    [Fact]
    public void OwnedDamageAndFreshAshReachTheSameAlertDispatch()
    {
        var sinks = new Sinks();
        var delivery = Delivery(7);
        var batch = delivery.Consequences with
        {
            Storage = delivery.Consequences.Storage with { LossCell = 19 },
            BuildingIgnitions = [23]
        };

        var summary = Create(sinks).ConsumeOwned(delivery with { Consequences = batch });

        Assert.Equal(3, summary.AshFieldNewAshCellCount);
        Assert.Equal(["ash", "begin", "alert", "feedback", "complete"], sinks.Dispatch);
        var feedback = Assert.IsType<TimberbornWorldConsequenceFeedbackInput>(sinks.Feedback);
        Assert.Equal(7u, feedback.Tick);
        Assert.Equal([23], feedback.BuildingIgnitions);
        Assert.Collection(feedback.Events,
            loss =>
            {
                Assert.Equal(TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss, loss.EventClass);
                Assert.Equal(FireLoss.Trees | FireLoss.Goods, loss.Loss);
                Assert.Equal(6, loss.SourceEventCount);
                Assert.Equal(19, loss.FocusCellIndex);
            },
            ash =>
            {
                Assert.Equal(TimberbornWorldConsequenceFeedbackClass.AshAftermath, ash.EventClass);
                Assert.Equal(3, ash.SourceEventCount);
                Assert.Equal(1, ash.FocusCellIndex);
            });
    }

    [Fact]
    public void ForeignTickRejectsBeforeAnyPresentationAndLegacyEntryStillCallsLegacyEffects()
    {
        var sinks = new Sinks(); var consumer = Create(sinks);
        var delivery = Delivery(7);
        Assert.Throws<ArgumentException>(() => consumer.ConsumeOwned(delivery with { Step = delivery.Step with { Tick = 8 } }));
        Assert.Equal(0, sinks.Visuals); Assert.Equal(0, sinks.Alerts); Assert.Equal(0, sinks.Debug);
        Assert.Throws<InvalidOperationException>(() => consumer.Consume(7, delivery.Step.Deltas.ToArray()));
    }

    private static TimberbornFireDeltaConsumer Create(Sinks sinks) => new(NullTimberbornFireLogSink.Instance,
        new(debugVisualSink: sinks, visualEffectSink: sinks, alertSink: sinks, gameplayConsequenceSink: sinks,
            burnDamageSink: sinks, treeBurnConsequenceSink: sinks, cropBurnConsequenceSink: sinks,
            buildingBurnoutConsequenceSink: sinks, storedGoodBurnConsequenceSink: sinks,
            structureBurnDamageRollbackSink: sinks, ashFieldSink: sinks));

    private static TimberbornOwnedStepDelivery Delivery(uint tick) => new(
        new([new CellDelta(1, PackedCell.Pack(2, 10, 1, 0, 0, 1), PackedCell.Pack(0, 10, 1, 0, 0, 0))], tick),
        new(0, 0, TimberbornBurnDamageApplySummary.Empty with { Tick = tick, DamageAppliedTargetCount = 1, TotalDamageApplied = 3 },
            TimberbornTreeBurnConsequenceSummary.Empty with { Tick = tick, YieldLost = 2 },
            TimberbornCropBurnConsequenceSummary.Empty with { Tick = tick },
            new(0, 0, 4, 0, 0, 0, 0, 0), 0, new(true, true, true, false)));

    private sealed class Sinks : ITimberbornFireDebugVisualSink, ITimberbornFireVisualEffectSink,
        ITimberbornWorldConsequenceFeedbackSink, ITimberbornFireGameplayConsequenceSink, ITimberbornBurnDamageSink,
        ITimberbornTreeBurnConsequenceSink, ITimberbornCropBurnConsequenceSink,
        ITimberbornBuildingBurnoutConsequenceSink, ITimberbornStoredGoodBurnConsequenceSink,
        ITimberbornStructureBurnDamageRollbackSink, ITimberbornAshFieldSink
    {
        internal int Visuals, Alerts, Debug;
        public void UpdateDebugVisualState(TimberbornFireDebugVisualCellState state) => Debug++;
        public void UpdateVisualEffect(TimberbornFireVisualEffectEvent effectEvent) => Visuals++;
        internal readonly List<string> Dispatch = [];
        internal TimberbornWorldConsequenceFeedbackInput? Feedback;

        public TimberbornAshFieldSummary ApplyConsequences(uint tick, IReadOnlyList<TimberbornFireCellDeltaDecision> decisions)
        {
            Dispatch.Add("ash");
            return TimberbornAshFieldSummary.Empty with { Tick = tick, NewAshCellCount = 3 };
        }

        public void BeginAlertDispatch(uint tick) => Dispatch.Add("begin");
        public void PublishAlert(TimberbornFireAlertEvent alertEvent)
        {
            Alerts++;
            Dispatch.Add("alert");
        }

        public void PublishConsequences(TimberbornWorldConsequenceFeedbackInput input)
        {
            Feedback = input;
            Dispatch.Add("feedback");
        }

        public void CompleteAlertDispatch(uint tick) => Dispatch.Add("complete");

        public void ApplyConsequence(TimberbornFireGameplayConsequence consequence) => throw new InvalidOperationException("Legacy gameplay");
        public TimberbornBurnDamageApplySummary ApplyDamage(uint tick, IReadOnlyList<TimberbornFireCellDeltaDecision> decisions) => throw new InvalidOperationException("Legacy damage");
        TimberbornTreeBurnConsequenceSummary ITimberbornTreeBurnConsequenceSink.ApplyConsequences(uint tick, IReadOnlyList<TimberbornFireCellDeltaDecision> decisions) => throw new InvalidOperationException("Legacy tree");
        TimberbornCropBurnConsequenceSummary ITimberbornCropBurnConsequenceSink.ApplyConsequences(uint tick, IReadOnlyList<TimberbornFireCellDeltaDecision> decisions) => throw new InvalidOperationException("Legacy crop");
        TimberbornBuildingBurnoutConsequenceSummary ITimberbornBuildingBurnoutConsequenceSink.ApplyConsequences(uint tick, IReadOnlyList<TimberbornFireCellDeltaDecision> decisions) => throw new InvalidOperationException("Legacy building");
        TimberbornStoredGoodBurnConsequenceSummary ITimberbornStoredGoodBurnConsequenceSink.ApplyConsequences(uint tick, IReadOnlyList<TimberbornFireCellDeltaDecision> decisions) => throw new InvalidOperationException("Legacy inventory");
        TimberbornStructureBurnDamageRollbackSummary ITimberbornStructureBurnDamageRollbackSink.ApplyConsequences(uint tick, IReadOnlyList<TimberbornFireCellDeltaDecision> decisions) => throw new InvalidOperationException("Legacy rollback");
    }
}
