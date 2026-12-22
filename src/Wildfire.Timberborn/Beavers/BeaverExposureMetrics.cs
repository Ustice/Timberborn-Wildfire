using Decision = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorDecision;
using State = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorStateEntry;
using Variant = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorVariant;
using static Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorAction;

namespace Wildfire.Timberborn.Beavers;

// Observations include deferred work. Only a completed delivery can advance
// dose or recovery counters. Capture and restore totals survive Clear().
internal struct BeaverExposureMetrics
{
    private int _decisionsEvaluated;
    private int _smokeDecisionsApplied;
    private int _toxicSmokeDecisionsApplied;
    private int _fireHeatDecisionsApplied;
    private int _noOpDecisionsApplied;
    private int _decisionsSkippedCooldown;
    private int _decisionsSkippedBatch;
    private int _failedDecisions;
    private int _unsupportedDecisions;
    private int _recoveryActions;
    private int _smokeExposedSamples;
    private int _smokeExposureAccumulatedSamples;
    private int _smokeCoughingEntered;
    private int _smokeCoughingRecovered;
    private int _smokeCoughingSlowdownsApplied;
    private int _smokeCoughingSlowdownsRecovered;
    private int _smokeRecoveryDecays;
    private int _smokeChokingSlowdownsApplied;
    private int _smokeChokingSlowdownsRecovered;
    private int _toxicSmokeExposedBeavers;
    private int _toxicSmokeExposureAccumulatedSamples;
    private int _toxicSmokeRecoveryDecays;
    private int _fireHeatExposedBeavers;
    private int _fireHeatActiveFlameContacts;
    private int _fireHeatRecoveryDecays;
    private uint? _lastDecisionTick;

    internal void Observed(in Decision decision, float flameThreshold)
    {
        _decisionsEvaluated++;
        if (decision.HasRespiratoryExposure) _smokeExposedSamples++;
        if (decision.Variant != Variant.FireHeat) return;

        _fireHeatExposedBeavers++;
        if (decision.MaxFire >= flameThreshold) _fireHeatActiveFlameContacts++;
    }

    internal void CoolingDown() => _decisionsSkippedCooldown++;
    internal void BudgetExhausted() => _decisionsSkippedBatch++;
    internal void Unsupported() => _unsupportedDecisions++;
    internal void Failed() => _failedDecisions++;

    internal void Applied(in Decision decision, int previousDose, int dose, TimberbornBeaverFieldBehaviorOptions options)
    {
        _lastDecisionTick = decision.Tick;
        if (decision.Action == NoOp) _noOpDecisionsApplied++;
        switch (decision.Variant)
        {
            case Variant.Smoke: _smokeDecisionsApplied++; break;
            case Variant.ToxicSmoke: _toxicSmokeDecisionsApplied++; break;
            case Variant.FireHeat: _fireHeatDecisionsApplied++; break;
        }

        // A successful heat action can still include a smoke dose.
        if (!decision.HasRespiratoryExposure) return;
        int added = decision.SmokeWeight(options);
        _smokeExposureAccumulatedSamples += added;
        if (decision.IsToxic)
        {
            _toxicSmokeExposedBeavers++;
            _toxicSmokeExposureAccumulatedSamples += added;
        }
        int threshold = options.SmokeCoughingThresholdSamples;
        if (previousDose < threshold && dose >= threshold) _smokeCoughingEntered++;
        if (decision.Action == CoughingWorkSlowdown) _smokeCoughingSlowdownsApplied++;
        if (decision.Action == ChokingWorkSlowdown) _smokeChokingSlowdownsApplied++;
    }

    internal void Recovered(State prior, State current, int coughThreshold)
    {
        _recoveryActions++;
        if (prior.LastVariant == Variant.FireHeat)
        {
            if (current.ConsecutiveFireHeatExposedSamples < prior.ConsecutiveFireHeatExposedSamples)
                _fireHeatRecoveryDecays++;
            return;
        }
        if (prior.LastVariant is not (Variant.Smoke or Variant.ToxicSmoke)) return;

        if (current.ConsecutiveExposedSamples < prior.ConsecutiveExposedSamples)
        {
            _smokeRecoveryDecays++;
            if (prior.LastVariant == Variant.ToxicSmoke) _toxicSmokeRecoveryDecays++;
        }
        if (prior.ConsecutiveExposedSamples >= coughThreshold && current.ConsecutiveExposedSamples < coughThreshold)
            _smokeCoughingRecovered++;

        // Only the first clean sample releases the work penalty. Later samples reduce the remaining dose.
        if (!prior.IsExposed) return;
        if (prior.LastAction == CoughingWorkSlowdown) _smokeCoughingSlowdownsRecovered++;
        if (prior.LastAction == ChokingWorkSlowdown) _smokeChokingSlowdownsRecovered++;
    }

    internal readonly TimberbornBeaverFieldBehaviorCounters Snapshot(int tracked, int saves, int loads) => new(
        DispatcherEnabled: true,
        TrackedBeaverCount: tracked,
        DecisionsEvaluated: _decisionsEvaluated,
        SmokeDecisionsApplied: _smokeDecisionsApplied,
        ToxicSmokeDecisionsApplied: _toxicSmokeDecisionsApplied,
        FireHeatDecisionsApplied: _fireHeatDecisionsApplied,
        NoOpDecisionsApplied: _noOpDecisionsApplied,
        DecisionsSkippedCooldown: _decisionsSkippedCooldown,
        DecisionsSkippedBatch: _decisionsSkippedBatch,
        FailedDecisions: _failedDecisions,
        UnsupportedDecisions: _unsupportedDecisions,
        RecoveryActions: _recoveryActions,
        SmokeExposedSamples: _smokeExposedSamples,
        SmokeExposureAccumulatedSamples: _smokeExposureAccumulatedSamples,
        SmokeCoughingEntered: _smokeCoughingEntered,
        SmokeCoughingRecovered: _smokeCoughingRecovered,
        SmokeCoughingSlowdownsApplied: _smokeCoughingSlowdownsApplied,
        SmokeCoughingSlowdownsRecovered: _smokeCoughingSlowdownsRecovered,
        SmokeRecoveryDecays: _smokeRecoveryDecays,
        SmokeChokingSlowdownsApplied: _smokeChokingSlowdownsApplied,
        SmokeChokingSlowdownsRecovered: _smokeChokingSlowdownsRecovered,
        ToxicSmokeExposedBeavers: _toxicSmokeExposedBeavers,
        ToxicSmokeExposureAccumulatedSamples: _toxicSmokeExposureAccumulatedSamples,
        ToxicSmokeRecoveryDecays: _toxicSmokeRecoveryDecays,
        FireHeatExposedBeavers: _fireHeatExposedBeavers,
        FireHeatActiveFlameContacts: _fireHeatActiveFlameContacts,
        FireHeatRecoveryDecays: _fireHeatRecoveryDecays,
        PersistenceSaveCount: saves,
        PersistenceLoadCount: loads,
        LastDecisionTick: _lastDecisionTick);
}
