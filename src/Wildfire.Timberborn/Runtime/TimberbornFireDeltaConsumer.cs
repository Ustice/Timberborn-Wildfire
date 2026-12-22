using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Publishes field effects and feedback; body consequences come from legacy sinks or completed owned delivery.</summary>
public sealed class TimberbornFireDeltaConsumer
{
    private readonly TimberbornFireDebugVisualStateSink _latestByCell = new();
    private readonly ITimberbornFireLogSink _logSink;
    private readonly TimberbornFireDeltaConsumerSinks _sinks;
    private FireDeltaHistory _history;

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

    public uint LastPositiveWaterChangedTick => _history.Water.Tick;
    public int LastPositiveWaterChangedCount => _history.Water.Count;
    public uint LastPositiveBuildingBurnoutAppliedTick => _history.Burnout.Tick;
    public int LastPositiveBuildingBurnoutAppliedCount => _history.Burnout.Count;
    public uint LastPositiveBurnDamageAppliedTick => _history.Burns.Tick;
    public int LastPositiveBurnDamageAppliedTargetCount => _history.Burns.Targets;
    public int LastPositiveBurnDamageTotalDamageApplied => _history.Burns.Damage;
    public uint LastPositiveStructureBurnDamageRollbackTick => _history.Rollback.Tick;
    public int LastPositiveStructureBurnDamageRollbackUnfinishedStageCount => _history.Rollback.Unfinished;
    public int LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount => _history.Rollback.Construction;
    public int LastPositiveStructureBurnDamageRollbackTotalDamageApplied => _history.Rollback.Damage;

    public IReadOnlyDictionary<int, TimberbornFireDebugVisualCellState> DebugVisualCells => _latestByCell.States;

    public void Reset()
    {
        _latestByCell.Clear();
        LastSummary = TimberbornFireDeltaConsumerSummary.Empty;
        _history = default;
    }

    public TimberbornFireDeltaConsumerSummary Consume(uint tick, ReadOnlySpan<CellDelta> deltas)
        => ConsumeCore(tick, deltas, null);

    internal TimberbornFireDeltaConsumerSummary ConsumeOwned(TimberbornOwnedStepDelivery delivery)
    {
        if (delivery.Consequences.Damage.Tick != delivery.Step.Tick)
            throw new ArgumentException("Owned consequences must belong to the completed step.");
        return ConsumeCore(delivery.Step.Tick, delivery.Step.ReadDeltas(), delivery.Consequences);
    }

    private TimberbornFireDeltaConsumerSummary ConsumeCore(uint tick, ReadOnlySpan<CellDelta> deltas,
        TimberbornOwnedConsequenceBatchResult? owned)
    {
        // Freeze the whole input before any callback. Keep the phases separate so
        // every debug state is visible before the first effect starts.
        var decisions = deltas.IsEmpty ? Array.Empty<TimberbornFireCellDeltaDecision>()
            : new TimberbornFireCellDeltaDecision[deltas.Length];
        for (int i = 0; i < deltas.Length; i++)
            decisions[i] = TimberbornFireCellDeltaDecision.FromDelta(deltas[i]);

        int debugCount = UpdateDebugCells(tick, decisions);
        int visualEffectFailureCount = ConsumeVisualEffects(tick, decisions, out int effectCount);
        var consequences = FireStepConsequences.Apply(tick, decisions, _sinks, in owned);
        var feedback = consequences.Feedback(tick, FirstAlertCell(decisions));
        int alertCount = ConsumeAlerts(tick, decisions, feedback);

        var summary = TimberbornFireDeltaConsumerSummary.FromDecisions(
            tick,
            decisions,
            debugCount,
            DebugVisualCells.Count,
            effectCount,
            visualEffectFailureCount,
            consequences.GameplayCount,
            consequences.Burnout,
            consequences.Rollback,
            consequences.Damage,
            consequences.Crops,
            consequences.Trees,
            consequences.Storage,
            consequences.Explosives,
            consequences.Detonators,
            consequences.Tunnels,
            consequences.Paths,
            consequences.Power,
            consequences.Water,
            consequences.Ash,
            alertCount);
        LastSummary = summary;
        _history.Observe(in summary);
        _logSink.StepInfo(LastSummary.ToLogToken());
        return LastSummary;
    }

    private int UpdateDebugCells(uint tick, ReadOnlySpan<TimberbornFireCellDeltaDecision> decisions)
    {
        int debugCount = 0;
        foreach (var decision in decisions)
        {
            if (!decision.ShouldUpdateDebugVisualState) continue;
            var state = TimberbornFireDebugVisualCellState.FromDecision(tick, decision);
            _latestByCell.UpdateDebugVisualState(state);
            _sinks.DebugVisualSink.UpdateDebugVisualState(state);
            debugCount++;
        }
        return debugCount;
    }

    private int ConsumeAlerts(
        uint tick,
        ReadOnlySpan<TimberbornFireCellDeltaDecision> decisions,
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

        int count = 0;
        foreach (var decision in decisions)
        {
            if (!decision.ShouldEmitAlert) continue;
            count++;
            if (!canPublishAlerts) continue;
            var alertEvent = TimberbornFireAlertEvent.FromDecision(tick, decision);
            try
            {
                _sinks.AlertSink.PublishAlert(alertEvent);
            }
            catch (Exception exception)
            {
                LogAlertFailure(tick, alertEvent.CellIndex, "publish", exception);
            }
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
        return count;
    }

    private static int? FirstAlertCell(ReadOnlySpan<TimberbornFireCellDeltaDecision> decisions)
    {
        foreach (var decision in decisions)
            if (decision.ShouldEmitAlert) return decision.CellIndex;
        return null;
    }

    private int ConsumeVisualEffects(uint tick, ReadOnlySpan<TimberbornFireCellDeltaDecision> decisions, out int count)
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

        count = 0;
        foreach (var decision in decisions)
        {
            if (!decision.ShouldTriggerVisualEffect) continue;
            count++;
            if (!canUpdateVisualEffects) continue;
            var effectEvent = TimberbornFireVisualEffectEvent.FromDecision(tick, decision);
            try
            {
                _sinks.VisualEffectSink.UpdateVisualEffect(effectEvent);
            }
            catch (Exception exception)
            {
                failureCount++;
                LogVisualEffectFailure(tick, effectEvent.CellIndex, "update", exception);
            }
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

    private static string FormatNumber(int? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string EscapeLogValue(string value)
    {
        return value.Replace('\\', '/').Replace('"', '\'');
    }
}

