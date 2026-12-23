using System.Diagnostics;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    internal event Action<TimberbornFireSystem>? PreparingFireTick;
    internal event Action<GpuFireStepResult>? CompletedFireTick;

    internal void DispatchFireUpdate(TimberbornFireUpdate update) =>
        _resources.ExcludeSavesDuringDispatch(() => DispatchFireUpdateCore(update));

    private void DispatchFireUpdateCore(TimberbornFireUpdate update)
    {
        try
        {
            var result = _dispatcher!.Update(update);
            if (!result.DidDispatch) return;
            if (result.Step is { } step) CompleteFireStep(step);
#if WILDFIRE_QUIET_TRACE
            QuietDispatchTrace.Complete(result.Step?.Tick, update.GameUpdateId);
#elif WILDFIRE_STEP_MESSAGES
            _logSink.Info(
                $"wildfire_timberborn_runtime_dispatched game_update_id={update.GameUpdateId} tick={result.Step?.Tick} delta_count={result.Step?.Deltas.Count}");
#endif
        }
        catch (Exception exception)
        {
            try
            {
                _logSink.Warning(
                    $"wildfire_timberborn_runtime_dispatch_failed game_update_id={update.GameUpdateId} message=\"{exception.Message}\"");
            }
            catch
            {
                // Preserve the original failure after recording the correct safety state.
            }
            throw;
        }
    }

    /// <summary>Run an explicit resource admission through ordinary native consequences and runtime publication.</summary>
    internal GpuFireStepResult DispatchResourceStep(Func<GpuFireStepResult> dispatch)
    {
        if (dispatch is null) throw new ArgumentNullException(nameof(dispatch));
        var system = _fireSystem ?? throw new InvalidOperationException("Resource dispatch requires an initialized fire system.");
        GpuFireStepResult result = default;
        _resources.ExcludeSavesDuringDispatch(() =>
        {
            result = system.TickResourceStep(dispatch);
            CompleteFireStep(result);
        });
        return result;
    }

    // The simulator has committed. If a native effect or a tick listener
    // fails, neither entry point may allow another step or a save.
    private void CompleteFireStep(GpuFireStepResult step)
    {
        try
        {
            ApplyStepEffects(step);
        }
        catch
        {
            _resources.InvalidateIncompleteDispatch();
            throw;
        }
    }

    private void ApplyStepEffects(GpuFireStepResult step)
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
