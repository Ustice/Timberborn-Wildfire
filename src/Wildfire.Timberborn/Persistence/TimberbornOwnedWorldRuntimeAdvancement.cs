using Wildfire.Core;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    // Called inside the normal runtime's dispatch scope. Complete native staging is still
    // required; this entry must not be put on the production cadence without bounded capture.
    internal TimberbornOwnedStepDelivery? AdvanceRuntimeNativeWorld(NativeResourceCoordinator resources,
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> captureDuringScope, CompletedHomeRepair? repair = null)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        return AdvanceRuntimeNativeWorld(resources, (grid, ids, _) => TimberbornOwnedLifecycleRead.CaptureRepeated(captureDuringScope, grid, ids), repair);
    }

    internal TimberbornOwnedStepDelivery? AdvanceRuntimeNativeWorld(NativeResourceCoordinator resources,
        NativeLifecycleReader captureDuringScope, CompletedHomeRepair? repair = null, int[]? workedSoil = null)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        RequireAvailable();
        if (!ReferenceEquals(_guard, resources))
            throw new InvalidOperationException("Owned advancement must share the runtime resource coordinator.");
        resources.RequireAttachedSimulator(Simulator);
        if (DesiredWorldCapability != TimberbornDesiredWorldCapability.CompleteStaged ||
            Simulator is not IFireSimMaterialResourceHandoffSimulator handoff)
            throw new NotSupportedException("Runtime advancement requires complete desired-world and material-handoff capabilities.");
        _operationActive = true;
        try
        {
            var inputs = new EnvironmentInputs(workedSoil ?? Array.Empty<int>());
            var prepared = resources.CaptureDuringDispatch(() => PrepareNativeLifecycle(captureDuringScope, inputs, repair));
            if (Simulator is TimberbornComputeFireSimulator compute && prepared.SoilChanges is { } soil)
                compute.RefreshSoil(soil);
            Publish(prepared);
            return Consumer.ConsumeRuntimeStep(() =>
            {
                foreach (var change in inputs.Changes) Simulator.RegisterChange(change);
                if (prepared.Handoff is null) return resources.Tick();
                FireSimMaterialHandoffReceipt? receipt = null;
                var step = resources.TickWithMaterialHandoff(handoff, prepared.Handoff, value =>
                {
                    receipt = value;
                    if (value.Accepted && prepared.Handoff.Requests[0].Mode == FireSimMaterialHandoffMode.Rebuild)
                        (repair ?? throw new InvalidOperationException("Missing approved home repair.")).Commit(prepared.Damage);
                });
                if (step is not null && receipt?.Accepted != true)
                    throw new InvalidOperationException("Owned runtime material reconciliation did not complete.");
                // The existing fairness scheduler can commit a resource after material handoff
                // in this same step, so ongoing native construction cannot starve responders.
                return step;
            }, resources);
        }
        finally { _operationActive = false; }
    }
}
