using System;
using System.Reflection;
using UnityEngine;
using Wildfire.Timberborn.Beavers;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// The packaged player omits dispatch logs. Read the completed step beside
// SMOKE_TICK so the audit can check the native bonus on that same update.
internal sealed class SmokeStepWatch(TimberbornFireRuntime runtime)
{
    private readonly Func<TimberbornBeaverFieldExposureSnapshot> _sample =
        Reader<TimberbornBeaverFieldExposureSnapshot>(runtime, "LastExposure");
    private readonly Func<TimberbornBeaverFieldBehaviorCounters> _counters =
        Reader<TimberbornBeaverFieldBehaviorCounters>(runtime, "BeaverBehavior");

    private static Func<T> Reader<T>(TimberbornFireRuntime host, string name)
    {
        var getter = typeof(TimberbornFireRuntime).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetGetMethod(true) ?? throw new MissingMemberException(name);
        return (Func<T>)getter.CreateDelegate(typeof(Func<T>), host);
    }

    internal void Observe(uint tick)
    {
        var sample = _sample();
        var c = _counters();
        Debug.Log($"SMOKE_STEP tick={tick} available={sample.IsAvailable.ToString().ToLowerInvariant()} " +
            $"living_only=true sampled_beavers={sample.SampledBeavers} exposed_beavers={sample.ExposedBeavers} " +
            $"skipped_no_position_api={sample.SkippedNoPositionApi} skipped_bounded_sampling={sample.SkippedBoundedSampling} " +
            $"tainted_aftermath_cells={sample.TaintedAftermathCells} dispatcher_enabled={c.DispatcherEnabled.ToString().ToLowerInvariant()} " +
            $"tracked_beavers={c.TrackedBeaverCount} decisions_evaluated={c.DecisionsEvaluated} " +
            $"smoke_decisions_applied={c.SmokeDecisionsApplied} toxic_smoke_decisions_applied={c.ToxicSmokeDecisionsApplied} " +
            $"decisions_skipped_cooldown={c.DecisionsSkippedCooldown} decisions_skipped_batch={c.DecisionsSkippedBatch} " +
            $"unsupported_decisions={c.UnsupportedDecisions} failed_decisions={c.FailedDecisions} " +
            $"fire_heat_decisions_applied={c.FireHeatDecisionsApplied} smoke_exposed_samples={c.SmokeExposedSamples} " +
            $"smoke_exposure_accumulated_samples={c.SmokeExposureAccumulatedSamples} smoke_recovery_decays={c.SmokeRecoveryDecays} " +
            $"smoke_choking_slowdowns_applied={c.SmokeChokingSlowdownsApplied} " +
            $"smoke_choking_slowdowns_recovered={c.SmokeChokingSlowdownsRecovered}");
    }
}
