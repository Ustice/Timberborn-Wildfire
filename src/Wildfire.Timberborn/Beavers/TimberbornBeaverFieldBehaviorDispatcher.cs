namespace Wildfire.Timberborn.Beavers;

public sealed class TimberbornBeaverFieldBehaviorDispatcher
{
    private readonly ITimberbornBeaverFieldBehaviorActuator _actuator;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly Dictionary<string, TimberbornBeaverFieldBehaviorStateEntry> _statesByBeaverId =
        new(StringComparer.Ordinal);
    private BeaverExposureBatch? _spare;
    private BeaverExposureMetrics _metrics;
    private int _persistenceSaveCount;
    private int _persistenceLoadCount;

    public TimberbornBeaverFieldBehaviorDispatcher(
        ITimberbornBeaverFieldBehaviorActuator actuator,
        ITimberbornFireLogSink logSink,
        TimberbornBeaverFieldBehaviorOptions? options = null)
    {
        _actuator = actuator ?? throw new ArgumentNullException(nameof(actuator));
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        Options = options ?? TimberbornBeaverFieldBehaviorOptions.Default;
    }

    public TimberbornBeaverFieldBehaviorOptions Options { get; }
    internal SmokeWarning NewSmokeReactions { get; private set; }

    internal IEnumerable<TimberbornBeaverFieldBehaviorStateEntry> ActiveSmokeReactions =>
        _statesByBeaverId.Values.Where(entry => entry.IsExposed && entry.ConsecutiveExposedSamples > 0 &&
            IsSmokeReactionVariant(entry.LastVariant) && IsSmokeReactionAction(entry.LastAction));

    internal bool AppliedSlowdown(string id, uint tick) =>
        _statesByBeaverId.TryGetValue(id, out var state) && state.IsExposed && state.LastDecisionTick == tick &&
        state.LastAction is TimberbornBeaverFieldBehaviorAction.CoughingWorkSlowdown or
            TimberbornBeaverFieldBehaviorAction.ChokingWorkSlowdown;

    public TimberbornBeaverFieldBehaviorCounters Counters =>
        _metrics.Snapshot(_statesByBeaverId.Count, _persistenceSaveCount, _persistenceLoadCount);

    public void Dispatch(TimberbornBeaverFieldExposureSnapshot exposure, uint? tick)
    {
        if (exposure is null)
        {
            throw new ArgumentNullException(nameof(exposure));
        }

        NewSmokeReactions = default;
        if (!exposure.IsAvailable)
        {
            BeaverExposureTrace.Dispatch(_logSink, tick, "exposure_unavailable", Counters);
            return;
        }

        // A native callback can dispatch again. Only the outer call owns
        // this batch until every recovery and application has finished.
        var batch = _spare ?? new BeaverExposureBatch();
        _spare = null;
        try
        {
            var samples = exposure.Classifications ?? Array.Empty<TimberbornBeaverFieldExposureClassification>();
            batch.Collect(samples, _statesByBeaverId);
            foreach (var prior in batch.Recoveries) Recover(prior, tick);

            // Unsupported and cooling residents never spend the application budget.
            int applied = 0;
            var pending = batch.InDecisionOrder(_statesByBeaverId);
            for (int i = 0; i < pending.Count; i++)
            {
                var decision = CreateDecision(pending[i].Sample, tick);
                if (ApplyDecision(decision, tick, applied < Options.MaxDecisionsPerDispatch)) applied++;
            }
        }
        finally
        {
            batch.Clear();
            _spare = batch;
        }

        BeaverExposureTrace.Dispatch(_logSink, tick, "dispatched", Counters);
    }

    public TimberbornBeaverFieldBehaviorSnapshot CaptureState()
    {
        _persistenceSaveCount++;
        return new TimberbornBeaverFieldBehaviorSnapshot(
            TimberbornBeaverFieldBehaviorSnapshot.CurrentPersistenceVersion,
            _statesByBeaverId.Values
                .OrderBy(static entry => entry.BeaverId, StringComparer.Ordinal)
                .ToArray());
    }

    public void RestoreState(TimberbornBeaverFieldBehaviorSnapshot? snapshot)
    {
        _persistenceLoadCount++;
        NewSmokeReactions = default;
        _statesByBeaverId.Clear();
        if (snapshot is null ||
            snapshot.PersistenceVersion != TimberbornBeaverFieldBehaviorSnapshot.CurrentPersistenceVersion)
        {
            return;
        }

        snapshot.Entries
            .Where(static entry =>
                entry.PersistenceVersion == TimberbornBeaverFieldBehaviorStateEntry.CurrentPersistenceVersion &&
                !string.IsNullOrWhiteSpace(entry.BeaverId))
            .GroupBy(static entry => entry.BeaverId, StringComparer.Ordinal)
            .Select(static group => group.First())
            .ToList()
            .ForEach(entry => _statesByBeaverId[entry.BeaverId] = entry);
    }

    public void Clear()
    {
        NewSmokeReactions = default;
        _spare = null;
        _statesByBeaverId.Clear();
        _metrics = default;
        _actuator.Clear();
    }

    private bool ApplyDecision(TimberbornBeaverFieldBehaviorDecision decision, uint? tick, bool budgetAvailable)
    {
        _metrics.Observed(decision, Options.ActiveFlameContactThreshold);
        if (IsCoolingDown(decision.BeaverId, tick))
        {
            _metrics.CoolingDown();
            return false;
        }
        if (!budgetAvailable)
        {
            _metrics.BudgetExhausted();
            return false;
        }

        bool hasPreviousState = _statesByBeaverId.TryGetValue(
            decision.BeaverId,
            out TimberbornBeaverFieldBehaviorStateEntry previous);
        int previousExposedSamples = hasPreviousState ? previous.ConsecutiveExposedSamples : 0;
        int previousFireHeatExposedSamples = hasPreviousState ? previous.ConsecutiveFireHeatExposedSamples : 0;
        int exposedSamples = decision.HasRespiratoryExposure
            ? previousExposedSamples + decision.SmokeWeight(Options)
            : Math.Max(0, previousExposedSamples - Options.SmokeRecoveryDecaySamples);
        int fireHeatExposedSamples = decision.Variant == TimberbornBeaverFieldBehaviorVariant.FireHeat
            ? previousFireHeatExposedSamples + 1
            : Math.Max(0, previousFireHeatExposedSamples - Options.FireHeatRecoveryDecaySamples);
        TimberbornBeaverFieldBehaviorDecision progressedDecision = decision with
        {
            Action = SelectAction(decision, exposedSamples),
        };

        var result = _actuator.Apply(progressedDecision);
        if (result.Status == TimberbornBeaverFieldBehaviorActuatorStatus.Unsupported &&
            decision.Variant == TimberbornBeaverFieldBehaviorVariant.FireHeat && decision.HasRespiratoryExposure)
        {
            // The unsupported heat attempt has made no native change. Keep one
            // observation, one cooldown and at most one successful application.
            var smoke = decision with { Variant = decision.IsToxic
                ? TimberbornBeaverFieldBehaviorVariant.ToxicSmoke : TimberbornBeaverFieldBehaviorVariant.Smoke };
            progressedDecision = smoke with { Action = SelectAction(smoke, exposedSamples) };
            fireHeatExposedSamples = previousFireHeatExposedSamples;
            result = _actuator.Apply(progressedDecision);
        }
        if (result.Status == TimberbornBeaverFieldBehaviorActuatorStatus.Unsupported)
        {
            _metrics.Unsupported();
            return false;
        }
        if (result.Status != TimberbornBeaverFieldBehaviorActuatorStatus.Applied)
        {
            _metrics.Failed();
            throw new TimberbornBeaverFieldDeliveryException(progressedDecision.BeaverId,
                new InvalidOperationException($"Actuator returned failed: {result.Reason}."));
        }

        try
        {
            _statesByBeaverId[decision.BeaverId] = new TimberbornBeaverFieldBehaviorStateEntry(
                TimberbornBeaverFieldBehaviorStateEntry.CurrentPersistenceVersion,
                progressedDecision.BeaverId,
                progressedDecision.Variant,
                progressedDecision.Action,
                tick ?? 0,
                exposedSamples,
                fireHeatExposedSamples,
                IsExposed: true);
            NewSmokeReactions = NewSmokeReactions.Include(progressedDecision, previous);
            _metrics.Applied(progressedDecision, previousExposedSamples, exposedSamples, Options);
        }
        catch (Exception exception)
        {
            throw new TimberbornBeaverFieldDeliveryException(decision.BeaverId, exception);
        }
        return true;
    }

    private bool IsCoolingDown(string beaverId, uint? tick)
    {
        return tick.HasValue &&
            _statesByBeaverId.TryGetValue(beaverId, out TimberbornBeaverFieldBehaviorStateEntry state) &&
            tick.Value >= state.LastDecisionTick &&
            tick.Value - state.LastDecisionTick < Options.DecisionCooldownTicks;
    }

    private void Recover(TimberbornBeaverFieldBehaviorStateEntry entry, uint? tick)
    {
        TimberbornBeaverFieldBehaviorActuatorResult result = _actuator.Recover(entry, tick);
        if (result.Status == TimberbornBeaverFieldBehaviorActuatorStatus.Unsupported)
        {
            _metrics.Unsupported();
            return;
        }
        if (result.Status != TimberbornBeaverFieldBehaviorActuatorStatus.Applied)
        {
            _metrics.Failed();
            throw new TimberbornBeaverFieldDeliveryException(entry.BeaverId,
                new InvalidOperationException($"Recovery actuator returned failed: {result.Reason}."));
        }

        try
        {
            var recovered = entry with
            {
                IsExposed = false,
                ConsecutiveExposedSamples = RecoverySmokeExposedSamples(entry.ConsecutiveExposedSamples),
                ConsecutiveFireHeatExposedSamples =
                    RecoveryFireHeatExposedSamples(entry.ConsecutiveFireHeatExposedSamples),
            };
            _statesByBeaverId[entry.BeaverId] = recovered;
            _metrics.Recovered(entry, recovered, Options.SmokeCoughingThresholdSamples);
        }
        catch (Exception exception)
        {
            throw new TimberbornBeaverFieldDeliveryException(entry.BeaverId, exception);
        }
    }

    private int RecoverySmokeExposedSamples(int exposedSamples)
    {
        return Math.Max(0, exposedSamples - Options.SmokeRecoveryDecaySamples);
    }

    private int RecoveryFireHeatExposedSamples(int exposedSamples)
    {
        return Math.Max(0, exposedSamples - Options.FireHeatRecoveryDecaySamples);
    }

    private TimberbornBeaverFieldBehaviorAction SelectAction(
        TimberbornBeaverFieldBehaviorDecision decision,
        int exposedSamples)
    {
        if (decision.Variant == TimberbornBeaverFieldBehaviorVariant.FireHeat)
        {
            return TimberbornBeaverFieldBehaviorAction.FireHeatExposureAttempt;
        }

        if (!decision.HasRespiratoryExposure)
        {
            return TimberbornBeaverFieldBehaviorAction.NoOp;
        }

        if (exposedSamples >= Options.SmokeChokingThresholdSamples)
        {
            return TimberbornBeaverFieldBehaviorAction.ChokingWorkSlowdown;
        }

        return IsSmokeCoughing(exposedSamples)
            ? TimberbornBeaverFieldBehaviorAction.CoughingWorkSlowdown
            : TimberbornBeaverFieldBehaviorAction.NoOp;
    }

    private bool IsSmokeCoughing(int exposedSamples)
    {
        return exposedSamples >= Options.SmokeCoughingThresholdSamples;
    }

    private static bool IsSmokeReactionVariant(TimberbornBeaverFieldBehaviorVariant variant)
    {
        return variant is TimberbornBeaverFieldBehaviorVariant.Smoke or
            TimberbornBeaverFieldBehaviorVariant.ToxicSmoke;
    }

    private static bool IsSmokeReactionAction(TimberbornBeaverFieldBehaviorAction action)
    {
        return action is TimberbornBeaverFieldBehaviorAction.CoughingWorkSlowdown or
            TimberbornBeaverFieldBehaviorAction.ChokingWorkSlowdown;
    }

    private static TimberbornBeaverFieldBehaviorDecision CreateDecision(
        TimberbornBeaverFieldExposureClassification classification,
        uint? tick)
    {
        return new TimberbornBeaverFieldBehaviorDecision(
            classification.BeaverId,
            classification.X,
            classification.Y,
            classification.Z,
            SelectVariant(classification),
            TimberbornBeaverFieldBehaviorAction.NoOp,
            classification.RespiratoryExposureCells,
            classification.BurnExposureCells,
            classification.ContaminatedSmokeCells,
            classification.ToxicExposureCells,
            classification.SteamCells,
            classification.TaintedAftermathCells,
            classification.MaxFire,
            tick);
    }

    private static TimberbornBeaverFieldBehaviorVariant SelectVariant(
        TimberbornBeaverFieldExposureClassification classification)
    {
        if (classification.BurnExposureCells > 0)
        {
            return TimberbornBeaverFieldBehaviorVariant.FireHeat;
        }

        if (classification.ToxicExposureCells > 0 ||
            classification.ContaminatedSmokeCells > 0)
        {
            return TimberbornBeaverFieldBehaviorVariant.ToxicSmoke;
        }

        return TimberbornBeaverFieldBehaviorVariant.Smoke;
    }
}
