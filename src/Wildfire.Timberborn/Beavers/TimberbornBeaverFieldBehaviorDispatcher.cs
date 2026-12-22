using Decision = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorDecision;
using Outcome = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorActuatorStatus;
using State = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorStateEntry;
using Variant = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorVariant;
using static Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorAction;

namespace Wildfire.Timberborn.Beavers;

public sealed class TimberbornBeaverFieldBehaviorDispatcher
{
    private readonly ITimberbornBeaverFieldBehaviorActuator _actuator;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly Dictionary<string, State> _statesByBeaverId =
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

    internal IEnumerable<State> ActiveSmokeReactions =>
        _statesByBeaverId.Values.Where(entry => entry.IsExposed && entry.ConsecutiveExposedSamples > 0 &&
            entry.LastVariant is (Variant.Smoke or Variant.ToxicSmoke) && IsSlowdown(entry.LastAction));

    internal bool AppliedSlowdown(string id, uint tick) =>
        _statesByBeaverId.TryGetValue(id, out var state) && state.IsExposed && state.LastDecisionTick == tick &&
        IsSlowdown(state.LastAction);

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
                if (ApplyDecision(decision, applied < Options.MaxDecisionsPerDispatch)) applied++;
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
                entry.PersistenceVersion == State.CurrentPersistenceVersion &&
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

    private bool ApplyDecision(Decision decision, bool budgetAvailable)
    {
        _metrics.Observed(decision, Options.ActiveFlameContactThreshold);
        _statesByBeaverId.TryGetValue(decision.BeaverId, out var prior);
        if (decision.Tick is { } tick && prior is not null && tick >= prior.LastDecisionTick &&
            tick - prior.LastDecisionTick < Options.DecisionCooldownTicks)
        {
            _metrics.CoolingDown();
            return false;
        }
        if (!budgetAvailable)
        {
            _metrics.BudgetExhausted();
            return false;
        }

        int previousSmoke = prior?.ConsecutiveExposedSamples ?? 0;
        int previousHeat = prior?.ConsecutiveFireHeatExposedSamples ?? 0;
        int smoke = decision.HasRespiratoryExposure
            ? previousSmoke + decision.SmokeWeight(Options)
            : DecaySmoke(previousSmoke);
        bool attemptHeat = decision.Variant == Variant.FireHeat;
        int heat = attemptHeat ? previousHeat + 1 : DecayHeat(previousHeat);

        decision = decision with { Action = attemptHeat ? FireHeatExposureAttempt : SmokeAction(smoke) };
        var result = _actuator.Apply(decision);
        if (result.Status == Outcome.Unsupported && attemptHeat && decision.HasRespiratoryExposure)
        {
            // Only an unsupported heat action guarantees no native change.
            // Retry the smoke component without advancing or decaying heat.
            heat = previousHeat;
            decision = decision with
            {
                Variant = decision.IsToxic ? Variant.ToxicSmoke : Variant.Smoke,
                Action = SmokeAction(smoke),
            };
            result = _actuator.Apply(decision);
        }
        if (!Delivered(decision.BeaverId, result, "Actuator")) return false;

        try
        {
            _statesByBeaverId[decision.BeaverId] = new State(
                State.CurrentPersistenceVersion,
                decision.BeaverId,
                decision.Variant,
                decision.Action,
                decision.Tick ?? 0,
                smoke,
                heat,
                IsExposed: true);
            NewSmokeReactions = NewSmokeReactions.Include(decision, prior);
            _metrics.Applied(decision, previousSmoke, smoke, Options);
        }
        catch (Exception exception)
        {
            throw new TimberbornBeaverFieldDeliveryException(decision.BeaverId, exception);
        }
        return true;
    }

    private void Recover(State entry, uint? tick)
    {
        var result = _actuator.Recover(entry, tick);
        if (!Delivered(entry.BeaverId, result, "Recovery actuator")) return;

        try
        {
            var recovered = entry with
            {
                IsExposed = false,
                ConsecutiveExposedSamples = DecaySmoke(entry.ConsecutiveExposedSamples),
                ConsecutiveFireHeatExposedSamples = DecayHeat(entry.ConsecutiveFireHeatExposedSamples),
            };
            _statesByBeaverId[entry.BeaverId] = recovered;
            _metrics.Recovered(entry, recovered, Options.SmokeCoughingThresholdSamples);
        }
        catch (Exception exception)
        {
            throw new TimberbornBeaverFieldDeliveryException(entry.BeaverId, exception);
        }
    }

    private bool Delivered(string id, TimberbornBeaverFieldBehaviorActuatorResult result, string operation)
    {
        if (result.Status == Outcome.Applied) return true;
        if (result.Status == Outcome.Unsupported)
        {
            _metrics.Unsupported();
            return false;
        }

        _metrics.Failed();
        throw new TimberbornBeaverFieldDeliveryException(id,
            new InvalidOperationException($"{operation} returned failed: {result.Reason}."));
    }

    private int DecaySmoke(int dose) => Math.Max(0, dose - Options.SmokeRecoveryDecaySamples);
    private int DecayHeat(int dose) => Math.Max(0, dose - Options.FireHeatRecoveryDecaySamples);

    private TimberbornBeaverFieldBehaviorAction SmokeAction(int smoke)
    {
        if (smoke >= Options.SmokeChokingThresholdSamples) return ChokingWorkSlowdown;
        return smoke >= Options.SmokeCoughingThresholdSamples ? CoughingWorkSlowdown : NoOp;
    }

    private static bool IsSlowdown(TimberbornBeaverFieldBehaviorAction action) =>
        action is CoughingWorkSlowdown or ChokingWorkSlowdown;

    private static Decision CreateDecision(
        TimberbornBeaverFieldExposureClassification classification,
        uint? tick)
    {
        return new Decision(
            classification.BeaverId,
            classification.X,
            classification.Y,
            classification.Z,
            SelectVariant(classification),
            NoOp,
            classification.RespiratoryExposureCells,
            classification.BurnExposureCells,
            classification.ContaminatedSmokeCells,
            classification.ToxicExposureCells,
            classification.SteamCells,
            classification.TaintedAftermathCells,
            classification.MaxFire,
            tick);
    }

    private static Variant SelectVariant(TimberbornBeaverFieldExposureClassification sample)
    {
        if (sample.BurnExposureCells > 0) return Variant.FireHeat;
        if (sample.ToxicExposureCells > 0 || sample.ContaminatedSmokeCells > 0) return Variant.ToxicSmoke;
        return Variant.Smoke;
    }
}
