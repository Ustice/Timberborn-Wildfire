using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Publishes field effects and feedback; body consequences come from legacy sinks or completed owned delivery.</summary>
public sealed class TimberbornFireDeltaConsumer
{
    private readonly Dictionary<int, TimberbornFireDebugVisualCellState> _debugVisualCells = new();
    private readonly ITimberbornFireLogSink _logSink;
    private readonly TimberbornFireDeltaConsumerSinks _sinks;

    public TimberbornFireDeltaConsumer(ITimberbornFireLogSink logSink)
        : this(logSink, TimberbornFireDeltaConsumerSinks.Null)
    {
    }

    public TimberbornFireDeltaConsumer(ITimberbornFireLogSink logSink, TimberbornFireDeltaConsumerSinks sinks)
    {
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        _sinks = sinks ?? throw new ArgumentNullException(nameof(sinks));
        LastSummary = TimberbornFireDeltaConsumerSummary.Empty;
    }

    public TimberbornFireDeltaConsumerSummary LastSummary { get; private set; }

    public uint LastPositiveWaterChangedTick { get; private set; }

    public int LastPositiveWaterChangedCount { get; private set; }

    public uint LastPositiveBuildingBurnoutAppliedTick { get; private set; }

    public int LastPositiveBuildingBurnoutAppliedCount { get; private set; }

    public uint LastPositiveBurnDamageAppliedTick { get; private set; }

    public int LastPositiveBurnDamageAppliedTargetCount { get; private set; }

    public int LastPositiveBurnDamageTotalDamageApplied { get; private set; }

    public uint LastPositiveStructureBurnDamageRollbackTick { get; private set; }

    public int LastPositiveStructureBurnDamageRollbackUnfinishedStageCount { get; private set; }

    public int LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount { get; private set; }


    public int LastPositiveStructureBurnDamageRollbackTotalDamageApplied { get; private set; }

    public IReadOnlyDictionary<int, TimberbornFireDebugVisualCellState> DebugVisualCells => _debugVisualCells;

    public void Reset()
    {
        _debugVisualCells.Clear();
        LastSummary = TimberbornFireDeltaConsumerSummary.Empty;
        LastPositiveWaterChangedTick = 0;
        LastPositiveWaterChangedCount = 0;
        LastPositiveBuildingBurnoutAppliedTick = 0;
        LastPositiveBuildingBurnoutAppliedCount = 0;
        LastPositiveBurnDamageAppliedTick = 0;
        LastPositiveBurnDamageAppliedTargetCount = 0;
        LastPositiveBurnDamageTotalDamageApplied = 0;
        LastPositiveStructureBurnDamageRollbackTick = 0;
        LastPositiveStructureBurnDamageRollbackUnfinishedStageCount = 0;
        LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount = 0;
        LastPositiveStructureBurnDamageRollbackTotalDamageApplied = 0;
    }

    public TimberbornFireDeltaConsumerSummary Consume(uint tick, ReadOnlySpan<CellDelta> deltas)
        => ConsumeCore(tick, deltas, null);

    internal TimberbornFireDeltaConsumerSummary ConsumeOwned(TimberbornOwnedStepDelivery delivery)
    {
        if (delivery.Consequences.Damage.Tick != delivery.Step.Tick)
            throw new ArgumentException("Owned consequences must belong to the completed step.");
        return ConsumeCore(delivery.Step.Tick, delivery.Step.Deltas.ToArray(), delivery.Consequences);
    }

    private TimberbornFireDeltaConsumerSummary ConsumeCore(uint tick, ReadOnlySpan<CellDelta> deltas,
        TimberbornOwnedConsequenceBatchResult? owned)
    {
        TimberbornFireCellDeltaDecision[] decisions = deltas
            .ToArray()
            .Select(TimberbornFireCellDeltaDecision.FromDelta)
            .ToArray();

        TimberbornFireDebugVisualCellState[] debugVisualStates = decisions
            .Where(static decision => decision.ShouldUpdateDebugVisualState)
            .Select(decision => TimberbornFireDebugVisualCellState.FromDecision(tick, decision))
            .ToArray();

        Array.ForEach(debugVisualStates, state =>
        {
            _debugVisualCells[state.CellIndex] = state;
            _sinks.DebugVisualSink.UpdateDebugVisualState(state);
        });

        TimberbornFireVisualEffectEvent[] visualEffectEvents = decisions
            .Where(static decision => decision.ShouldTriggerVisualEffect)
            .Select(decision => TimberbornFireVisualEffectEvent.FromDecision(tick, decision))
            .ToArray();
        int visualEffectFailureCount = ConsumeVisualEffects(tick, visualEffectEvents);

        TimberbornFireGameplayConsequence[] gameplayConsequences = decisions
            .Where(static decision => decision.ShouldApplyGameplayConsequence)
            .Select(decision => TimberbornFireGameplayConsequence.FromDecision(tick, decision))
            .ToArray();
        if (owned is null) Array.ForEach(gameplayConsequences, _sinks.GameplayConsequenceSink.ApplyConsequence);

        TimberbornBurnDamageApplySummary burnDamageSummary = owned?.Damage ?? _sinks.BurnDamageSink.ApplyDamage(tick, decisions);
        TimberbornCropBurnConsequenceSummary cropBurnSummary =
            owned?.Crops ?? _sinks.CropBurnConsequenceSink.ApplyConsequences(tick, decisions);
        TimberbornTreeBurnConsequenceSummary treeBurnSummary =
            owned?.Trees ?? _sinks.TreeBurnConsequenceSink.ApplyConsequences(tick, decisions);
        TimberbornBuildingBurnoutConsequenceSummary buildingBurnoutSummary =
            owned is null ? _sinks.BuildingBurnoutConsequenceSink.ApplyConsequences(tick, decisions) : TimberbornBuildingBurnoutConsequenceSummary.Empty;
        TimberbornStoredGoodBurnConsequenceSummary storedGoodBurnSummary =
            owned is { } applied ? DescribeOwnedStorage(applied.Storage) : _sinks.StoredGoodBurnConsequenceSink.ApplyConsequences(tick, decisions);
        TimberbornStructureBurnDamageRollbackSummary structureBurnDamageRollbackSummary =
            owned is null ? _sinks.StructureBurnDamageRollbackSink.ApplyConsequences(tick, decisions) : TimberbornStructureBurnDamageRollbackSummary.Empty;
        TimberbornExplosiveInfrastructureConsequenceSummary explosiveInfrastructureSummary =
            _sinks.ExplosiveInfrastructureConsequenceSink.ApplyConsequences(tick, decisions);
        TimberbornDetonatorFireSafetySummary detonatorFireSafetySummary =
            _sinks.DetonatorFireSafetySink.ApplyConsequences(tick, decisions);
        TimberbornTunnelFireSummary tunnelFireSummary =
            _sinks.TunnelFireSink.ApplyConsequences(tick, decisions);
        TimberbornPathInfrastructureFireSummary pathInfrastructureSummary =
            _sinks.PathInfrastructureFireSink.ApplyConsequences(tick, decisions);
        TimberbornPowerInfrastructureFireSummary powerInfrastructureSummary =
            _sinks.PowerInfrastructureFireSink.ApplyConsequences(tick, decisions);
        TimberbornWaterInfrastructureFireSummary waterInfrastructureSummary =
            _sinks.WaterInfrastructureFireSink.ApplyConsequences(tick, decisions);
        TimberbornAshFieldSummary ashFieldSummary =
            _sinks.AshFieldSink.ApplyConsequences(tick, decisions);

        TimberbornFireAlertEvent[] alertEvents = decisions
            .Where(static decision => decision.ShouldEmitAlert)
            .Select(decision => TimberbornFireAlertEvent.FromDecision(tick, decision))
            .ToArray();
        TimberbornWorldConsequenceFeedbackInput worldConsequenceFeedback =
            CreateWorldConsequenceFeedback(
                tick,
                alertEvents,
                buildingBurnoutSummary,
                structureBurnDamageRollbackSummary,
                cropBurnSummary,
                treeBurnSummary,
                storedGoodBurnSummary,
                explosiveInfrastructureSummary,
                detonatorFireSafetySummary,
                tunnelFireSummary,
                pathInfrastructureSummary,
                powerInfrastructureSummary,
                waterInfrastructureSummary,
                ashFieldSummary);
        if (owned?.BuildingIgnitions is { Count: > 0 } cells)
            worldConsequenceFeedback = worldConsequenceFeedback with { BuildingIgnitions = cells };
        ConsumeAlerts(tick, alertEvents, worldConsequenceFeedback);

        LastSummary = TimberbornFireDeltaConsumerSummary.FromDecisions(
            tick,
            decisions,
            debugVisualStates.Length,
            _debugVisualCells.Count,
            visualEffectEvents.Length,
            visualEffectFailureCount,
            owned is null ? gameplayConsequences.Length : 0,
            buildingBurnoutSummary,
            structureBurnDamageRollbackSummary,
            burnDamageSummary,
            cropBurnSummary,
            treeBurnSummary,
            storedGoodBurnSummary,
            explosiveInfrastructureSummary,
            detonatorFireSafetySummary,
            tunnelFireSummary,
            pathInfrastructureSummary,
            powerInfrastructureSummary,
            waterInfrastructureSummary,
            ashFieldSummary,
            alertEvents.Length);
        if (LastSummary.WaterChangedCount > 0)
        {
            LastPositiveWaterChangedTick = tick;
            LastPositiveWaterChangedCount = LastSummary.WaterChangedCount;
        }
        if (LastSummary.BuildingBurnoutAppliedConsequenceCount > 0)
        {
            LastPositiveBuildingBurnoutAppliedTick = tick;
            LastPositiveBuildingBurnoutAppliedCount = LastSummary.BuildingBurnoutAppliedConsequenceCount;
        }
        if (LastSummary.BurnDamageAppliedTargetCount > 0 || LastSummary.BurnDamageTotalDamageApplied > 0)
        {
            LastPositiveBurnDamageAppliedTick = tick;
            LastPositiveBurnDamageAppliedTargetCount = LastSummary.BurnDamageAppliedTargetCount;
            LastPositiveBurnDamageTotalDamageApplied = LastSummary.BurnDamageTotalDamageApplied;
        }
        if (ShouldUpdateLastPositiveStructureBurnDamageRollbackEvidence(LastSummary))
        {
            LastPositiveStructureBurnDamageRollbackTick = tick;
            LastPositiveStructureBurnDamageRollbackUnfinishedStageCount =
                LastSummary.StructureBurnDamageRollbackUnfinishedStageCount;
            LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount =
                LastSummary.StructureBurnDamageRollbackConstructionPhaseEnteredCount;
            LastPositiveStructureBurnDamageRollbackTotalDamageApplied =
                LastSummary.StructureBurnDamageRollbackTotalDamageApplied;
        }

        _logSink.StepInfo(LastSummary.ToLogToken());
        return LastSummary;
    }

    private bool ShouldUpdateLastPositiveStructureBurnDamageRollbackEvidence(
        TimberbornFireDeltaConsumerSummary summary)
    {
        int incomingRank = StructureBurnDamageRollbackEvidenceRank(summary);
        if (incomingRank <= 0)
        {
            return false;
        }

        return incomingRank >= LastPositiveStructureBurnDamageRollbackEvidenceRank();
    }

    private int LastPositiveStructureBurnDamageRollbackEvidenceRank()
    {
        if (LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount > 0)
        {
            return 4;
        }

        if (LastPositiveStructureBurnDamageRollbackTotalDamageApplied > 0)
        {
            return 3;
        }

        return LastPositiveStructureBurnDamageRollbackUnfinishedStageCount > 0 ? 1 : 0;
    }

    private static int StructureBurnDamageRollbackEvidenceRank(TimberbornFireDeltaConsumerSummary summary)
    {
        if (summary.StructureBurnDamageRollbackConstructionPhaseEnteredCount > 0)
        {
            return 4;
        }

        if (summary.StructureBurnDamageRollbackTotalDamageApplied > 0)
        {
            return 3;
        }

        return summary.StructureBurnDamageRollbackUnfinishedStageCount > 0 ? 1 : 0;
    }

    private void ConsumeAlerts(
        uint tick,
        IReadOnlyList<TimberbornFireAlertEvent> alertEvents,
        TimberbornWorldConsequenceFeedbackInput worldConsequenceFeedback)
    {
        ITimberbornFireAlertDispatchSink? alertDispatchSink =
            _sinks.AlertSink as ITimberbornFireAlertDispatchSink;
        ITimberbornWorldConsequenceFeedbackSink? worldConsequenceFeedbackSink =
            _sinks.AlertSink as ITimberbornWorldConsequenceFeedbackSink;
        bool canPublishAlerts = true;
        bool didBeginAlertDispatch = false;

        if (alertDispatchSink is not null)
        {
            try
            {
                alertDispatchSink.BeginAlertDispatch(tick);
                didBeginAlertDispatch = true;
            }
            catch (Exception exception)
            {
                canPublishAlerts = false;
                LogAlertFailure(tick, null, "begin", exception);
            }
        }

        if (canPublishAlerts)
        {
            alertEvents
                .ToList()
                .ForEach(alertEvent =>
                {
                    try
                    {
                        _sinks.AlertSink.PublishAlert(alertEvent);
                    }
                    catch (Exception exception)
                    {
                        LogAlertFailure(tick, alertEvent.CellIndex, "publish", exception);
                    }
                });
        }

        if (canPublishAlerts && worldConsequenceFeedbackSink is not null)
        {
            try
            {
                worldConsequenceFeedbackSink.PublishConsequences(worldConsequenceFeedback);
            }
            catch (Exception exception)
            {
                LogAlertFailure(tick, null, "world_consequence", exception);
            }
        }

        if (alertDispatchSink is not null && didBeginAlertDispatch)
        {
            try
            {
                alertDispatchSink.CompleteAlertDispatch(tick);
            }
            catch (Exception exception)
            {
                LogAlertFailure(tick, null, "complete", exception);
            }
        }
    }

    private static TimberbornWorldConsequenceFeedbackInput CreateWorldConsequenceFeedback(
        uint tick,
        IReadOnlyList<TimberbornFireAlertEvent> alertEvents,
        TimberbornBuildingBurnoutConsequenceSummary buildingBurnoutSummary,
        TimberbornStructureBurnDamageRollbackSummary structureBurnDamageRollbackSummary,
        TimberbornCropBurnConsequenceSummary cropBurnSummary,
        TimberbornTreeBurnConsequenceSummary treeBurnSummary,
        TimberbornStoredGoodBurnConsequenceSummary storedGoodBurnSummary,
        TimberbornExplosiveInfrastructureConsequenceSummary explosiveInfrastructureSummary,
        TimberbornDetonatorFireSafetySummary detonatorFireSafetySummary,
        TimberbornTunnelFireSummary tunnelFireSummary,
        TimberbornPathInfrastructureFireSummary pathInfrastructureSummary,
        TimberbornPowerInfrastructureFireSummary powerInfrastructureSummary,
        TimberbornWaterInfrastructureFireSummary waterInfrastructureSummary,
        TimberbornAshFieldSummary ashFieldSummary)
    {
        int? activeFireFocusCell = alertEvents.Select(static alertEvent => (int?)alertEvent.CellIndex).FirstOrDefault();
        int structureOnFireEventCount = structureBurnDamageRollbackSummary.MatchedStructureCellCount;
        int dedupedStructureTargetCount =
            structureBurnDamageRollbackSummary.MatchedStructureCellCount -
                structureBurnDamageRollbackSummary.DuplicateStructureTargetSuppressedCount;
        int structureOnFireTargetCount = structureOnFireEventCount == 0
            ? 0
            : Math.Max(1, dedupedStructureTargetCount);
        int buildingDamageEvents =
            buildingBurnoutSummary.AppliedConsequenceCount +
            structureBurnDamageRollbackSummary.ClosedStructureCount +
            structureBurnDamageRollbackSummary.RepairEligibleCount +
            pathInfrastructureSummary.DamagedTargetCount +
            pathInfrastructureSummary.BlockedTargetCount +
            powerInfrastructureSummary.DamagedTargetCount +
            powerInfrastructureSummary.DisabledOrDisconnectedTargetCount +
            waterInfrastructureSummary.DamagedTargetCount +
            explosiveInfrastructureSummary.ArmedTargetCount +
            explosiveInfrastructureSummary.TriggeredTargetCount +
            detonatorFireSafetySummary.DisabledTargetCount +
            tunnelFireSummary.UnstableTargetCount +
            tunnelFireSummary.DestructionDeferredCount;
        int plantResourceEvents =
            cropBurnSummary.YieldLost +
            cropBurnSummary.KilledCropCount +
            treeBurnSummary.YieldLost +
            treeBurnSummary.KilledTreeCount +
            storedGoodBurnSummary.DestroyedItemCount;
        FireLoss losses = FireLoss.None;
        if (treeBurnSummary.YieldLost > 0 || treeBurnSummary.KilledTreeCount > 0) losses |= FireLoss.Trees;
        if (cropBurnSummary.YieldLost > 0 || cropBurnSummary.KilledCropCount > 0) losses |= FireLoss.Harvest;
        if (storedGoodBurnSummary.DestroyedItemCount > 0) losses |= FireLoss.Goods;
        int ashAftermathEvents =
            ashFieldSummary.SourceEventCount +
            ashFieldSummary.NewAshCellCount +
            ashFieldSummary.FertileAshCellCount +
            ashFieldSummary.TaintedAshCellCount +
            ashFieldSummary.DecayedAshCellCount +
            ashFieldSummary.GrowthAppliedGrowableCount +
            ashFieldSummary.GrowthSkippedTaintedCellCount;
        TimberbornWorldConsequenceFeedbackEvent[] events =
        {
            CreateFeedbackEvent(
                TimberbornWorldConsequenceFeedbackClass.StructureOnFire,
                tick,
                structureOnFireEventCount,
                structureOnFireTargetCount,
                activeFireFocusCell,
                FormatStructureOnFireDetail(structureOnFireTargetCount)),
            CreateFeedbackEvent(
                TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure,
                tick,
                buildingDamageEvents,
                buildingDamageEvents,
                activeFireFocusCell,
                "building damage/closure"),
            CreateFeedbackEvent(
                TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss,
                tick,
                plantResourceEvents,
                plantResourceEvents,
                storedGoodBurnSummary.LossCell ?? activeFireFocusCell,
                "plant/crop/resource loss") with { Loss = losses },
            CreateFeedbackEvent(
                TimberbornWorldConsequenceFeedbackClass.AshAftermath,
                tick,
                ashAftermathEvents,
                ashAftermathEvents,
                activeFireFocusCell,
                "ash aftermath"),
        };

        return new TimberbornWorldConsequenceFeedbackInput(
            tick,
            events.Where(static feedbackEvent => feedbackEvent.SourceEventCount > 0).ToArray());
    }

    private static string FormatStructureOnFireDetail(int structureCount)
    {
        return structureCount == 1
            ? "1 structure on fire"
            : $"{structureCount} structures on fire";
    }

    private static TimberbornWorldConsequenceFeedbackEvent CreateFeedbackEvent(
        TimberbornWorldConsequenceFeedbackClass eventClass,
        uint tick,
        int sourceEventCount,
        int affectedCellCount,
        int? focusCellIndex,
        string detail)
    {
        return new TimberbornWorldConsequenceFeedbackEvent(
            eventClass,
            tick,
            sourceEventCount,
            affectedCellCount,
            focusCellIndex,
            detail);
    }

    private int ConsumeVisualEffects(uint tick, IReadOnlyList<TimberbornFireVisualEffectEvent> visualEffectEvents)
    {
        ITimberbornFireVisualEffectDispatchSink? visualEffectDispatchSink =
            _sinks.VisualEffectSink as ITimberbornFireVisualEffectDispatchSink;
        int failureCount = 0;
        bool canUpdateVisualEffects = true;

        if (visualEffectDispatchSink is not null)
        {
            try
            {
                visualEffectDispatchSink.BeginVisualEffectDispatch(tick);
            }
            catch (Exception exception)
            {
                failureCount++;
                canUpdateVisualEffects = false;
                LogVisualEffectFailure(tick, null, "begin", exception);
            }
        }

        if (canUpdateVisualEffects)
        {
            visualEffectEvents
                .ToList()
                .ForEach(effectEvent =>
                {
                    try
                    {
                        _sinks.VisualEffectSink.UpdateVisualEffect(effectEvent);
                    }
                    catch (Exception exception)
                    {
                        failureCount++;
                        LogVisualEffectFailure(tick, effectEvent.CellIndex, "update", exception);
                    }
                });
        }

        if (visualEffectDispatchSink is not null)
        {
            try
            {
                visualEffectDispatchSink.CompleteVisualEffectDispatch(tick);
            }
            catch (Exception exception)
            {
                failureCount++;
                LogVisualEffectFailure(tick, null, "complete", exception);
            }
        }

        return failureCount;
    }

    private void LogVisualEffectFailure(uint tick, int? cellIndex, string stage, Exception exception)
    {
        _logSink.Warning(
            "wildfire_timberborn_visual_effect_sink_failed " +
            $"tick={tick} " +
            $"stage={stage} " +
            $"cell_index={FormatNumber(cellIndex)} " +
            $"message=\"{EscapeLogValue(exception.Message)}\"");
    }

    private void LogAlertFailure(uint tick, int? cellIndex, string stage, Exception exception)
    {
        _logSink.Warning(
            "wildfire_timberborn_alert_sink_failed " +
            $"tick={tick} " +
            $"stage={stage} " +
            $"cell_index={FormatNumber(cellIndex)} " +
            $"message=\"{EscapeLogValue(exception.Message)}\"");
    }

    private static TimberbornStoredGoodBurnConsequenceSummary DescribeOwnedStorage(TimberbornOwnedStorageEffectSummary storage)
        => TimberbornStoredGoodBurnConsequenceSummary.Empty with
        {
            LossCell = storage.LossCell,
            DestroyedItemCount = storage.DestroyedItems,
            HazardousGoodCount = storage.HazardousItems,
            ExplosiveBlastTriggeredCount = storage.ExplosiveBlasts,
            ContaminationPulseCellCount = storage.ContaminationPulseCells,
            UnknownResourceCount = storage.UnknownResources,
            SkippedNonBurnableItemCount = storage.NonBurnableItems,
        };

    private static string FormatNumber(int? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string EscapeLogValue(string value)
    {
        return value.Replace('\\', '/').Replace('"', '\'');
    }
}

