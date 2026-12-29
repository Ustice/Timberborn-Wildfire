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
            QuietDispatchTrace.Active?.Complete(result.Step?.Tick, update.GameUpdateId);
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
        long start = StepClock.Now;
        if (_onGround is not null && _ownedSession is { } session &&
            session.Simulator.TryObserveSettledField(out var cells, out _))
            _gpuFieldRenderer.Scorch.Advance(step.ReadDeltas(), cells, CurrentDayNumber(), _onGround);
        SyncAshReadModelFromSimulator(step.Tick);
        long ash = StepClock.Now;
        TryApplyTaintedAsh(step.Tick);
        long survey = StepClock.Now;
#if WILDFIRE_STEP_MESSAGES
        TracingAsh?.Invoke(step.Tick);
#endif
        long surveyed = StepClock.Now;
        TryQueueAshDecay(step.Tick);
        long effects = StepClock.Now;
        if (_fireSystem is { IsInitialized: true } fire)
            _residents.Observe(fire, step.Tick, _playerFireAlerts);
        long beavers = StepClock.Now;
        CompletedFireTick?.Invoke(step);
        long completed = StepClock.Now;
        _logSink.StepInfo(
            $"wildfire_timberborn_followup_profile tick={step.Tick} ash_sync_ms={StepClock.FormatMs(start, ash)} " +
            $"ash_effects_ms={StepClock.FormatMs(ash, effects)} qa_gatherer_ms={StepClock.FormatMs(survey, surveyed)} " +
            $"beavers_ms={StepClock.FormatMs(effects, beavers)} " +
            $"completed_events_ms={StepClock.FormatMs(beavers, completed)}");
    }
}
