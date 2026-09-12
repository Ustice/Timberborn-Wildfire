using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    // Called inside the normal runtime's dispatch scope. Complete native staging is still
    // required; this entry must not be put on the production cadence without bounded capture.
    internal TimberbornOwnedStepDelivery? AdvanceRuntimeNativeWorld(NativeResourceCoordinator resources,
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> captureDuringScope)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        RequireAvailable();
        if (!ReferenceEquals(_guard, resources))
            throw new InvalidOperationException("Owned advancement must share the runtime resource coordinator.");
        resources.RequireAttachedSimulator(Simulator);
        if (DesiredWorldCapability != TimberbornDesiredWorldCapability.CompleteStaged ||
            Simulator is not IFireSimMaterialHandoffSimulator handoff)
            throw new NotSupportedException("Runtime advancement requires complete desired-world and material-handoff capabilities.");
        _operationActive = true;
        try
        {
            var prepared = resources.CaptureDuringDispatch(() => PrepareNativeLifecycle(captureDuringScope));
            Registry = prepared.Registry; Damage = prepared.Damage; Consumer = prepared.Consumer;
            return Consumer.ConsumeRuntimeStep(() =>
            {
                if (prepared.Handoff is null) return resources.Tick();
                FireSimMaterialHandoffReceipt? receipt = null;
                var step = resources.TryHandoffMaterial(handoff, prepared.Handoff, value => receipt = value);
                if (step is not null && receipt?.Accepted != true)
                    throw new InvalidOperationException("Owned runtime material reconciliation did not complete.");
                // Material handoff owns this step. Pending water/ash jobs remain on their native
                // executors, and the unchanged resource scheduler considers them on the next step.
                return step;
            }, resources);
        }
        finally { _operationActive = false; }
    }
}
