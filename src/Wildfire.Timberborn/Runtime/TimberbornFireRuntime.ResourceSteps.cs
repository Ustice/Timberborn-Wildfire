using Wildfire.Core;
using System.Diagnostics;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    /// <summary>Run an explicit resource admission through ordinary native consequences and runtime publication.</summary>
    internal GpuFireStepResult DispatchResourceStep(Func<GpuFireStepResult> dispatch)
    {
        if (dispatch is null) throw new ArgumentNullException(nameof(dispatch));
        var system = _fireSystem ?? throw new InvalidOperationException("Resource dispatch requires an initialized fire system.");
        GpuFireStepResult result = default;
        _resources.ExcludeSavesDuringDispatch(() =>
        {
            result = system.TickResourceStep(dispatch);
            try { CompleteFireStep(result); }
            catch
            {
                _resources.InvalidateIncompleteDispatch();
                throw;
            }
        });
        return result;
    }

    private void CompleteFireStep(GpuFireStepResult step)
    {
        long start = Stopwatch.GetTimestamp();
        if (_onGround is not null && _ownedSession is { } session &&
            session.Simulator.TryObserveSettledField(out var cells, out _))
            _gpuFieldRenderer.Scorch.Advance(step.ReadDeltas(), cells, CurrentDayNumber(), _onGround);
        SyncAshReadModelFromSimulator(step.Tick);
        long ash = Stopwatch.GetTimestamp();
        TryApplyAshWorldEffects(step.Tick);
        long effects = Stopwatch.GetTimestamp();
        if (_fireSystem is { IsInitialized: true } fire)
            _residents.Observe(fire, step.Tick, _playerFireAlerts);
        long beavers = Stopwatch.GetTimestamp();
        CompletedFireTick?.Invoke(step);
        double scale = 1000d / Stopwatch.Frequency;
        _logSink.StepInfo(FormattableString.Invariant(
            $"wildfire_timberborn_followup_profile tick={step.Tick} ash_sync_ms={(ash - start) * scale:F3} ash_effects_ms={(effects - ash) * scale:F3} beavers_ms={(beavers - effects) * scale:F3} completed_events_ms={(Stopwatch.GetTimestamp() - beavers) * scale:F3}"));
    }
}
