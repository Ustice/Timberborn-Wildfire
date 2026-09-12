using Wildfire.Core;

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
        SyncAshReadModelFromSimulator(step.Tick);
        TryApplyAshWorldEffects(step.Tick);
        TryDispatchBeaverFieldBehavior(step.Tick);
        CompletedFireTick?.Invoke(step);
    }
}
