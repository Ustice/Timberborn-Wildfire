using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornOwnedDeltaConsumer
{
    // The runtime excludes saves across the complete dispatch. Resource executors own
    // their commit latch during the step; owned consequences acquire it only afterward.
    internal TimberbornOwnedStepDelivery? ConsumeRuntimeStep(Func<GpuFireStepResult?> step,
        NativeResourceCoordinator resources)
    {
        if (step is null) throw new ArgumentNullException(nameof(step));
        if (!ReferenceEquals(_guard, resources))
            throw new InvalidOperationException("Runtime delivery must use the consumer's resource coordinator.");
        if (_consuming) throw new InvalidOperationException("Owned consequence delivery cannot reenter.");
        resources.RequireDispatchInProgress();
        _consuming = true;
        try
        {
            GpuFireStepResult? result;
            try { result = step(); }
            catch (FireSimStepInputException exception) when (exception.Outcome == FireSimStepInputOutcome.NotApplied)
            { throw; }
            catch
            {
                // A committed or uncertain step has no complete owned delivery to save.
                resources.InvalidateIncompleteDispatch();
                throw;
            }
            if (result is not { } completed) return null;
            TimberbornOwnedStepDelivery? delivered = null;
            resources.TransferInventory(() =>
            {
                var prepared = PrepareDelivery(_origins.Resolve(completed.Deltas.ToArray()));
                delivered = new(completed, ApplyDelivery(completed.Tick, prepared));
            });
            return delivered;
        }
        finally { _consuming = false; }
    }
}
