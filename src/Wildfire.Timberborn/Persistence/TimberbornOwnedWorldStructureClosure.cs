using Wildfire.Core;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
    // The sealed native adapter consumes the requests synchronously. The
    // session survives material rebuilds, unlike the consumer and its origins.
    private readonly List<TimberbornOwnedStructureClosure> _runtimeClosures = new();

    internal TimberbornOwnedStructureClosureResult SynchronizeRuntimeStructureClosure(
        TimberbornOwnedStructureClosureApi api, NativeResourceCoordinator resources)
    {
        if (api is null) throw new ArgumentNullException(nameof(api));
        RequireAvailable();
        if (!ReferenceEquals(_guard, resources)) throw new InvalidOperationException("Owned closure requires the shared coordinator.");
        resources.RequireAttachedSimulator(Simulator);
        _operationActive = true;
        try
        {
            var desired = resources.CaptureDuringDispatch(() => CaptureStructureClosure(_runtimeClosures));
            TimberbornOwnedStructureClosureResult result = default;
            resources.TransferInventory(() => result = api.Synchronize(desired));
            return result;
        }
        finally
        {
            _runtimeClosures.Clear();
            _operationActive = false;
        }
    }

    /// <summary>Explicit publication after staging, or after a completed step. Restore staging has no native effects.</summary>
    public TimberbornOwnedStructureClosureResult SynchronizeStructureClosure(ITimberbornOwnedStructureClosureApi api)
    {
        if (api is null) throw new ArgumentNullException(nameof(api));
        RequireUsable();
        _operationActive = true;
        try
        {
            // External readers are allowed to keep their snapshot.
            var desired = _guard.CaptureAtRest(() => CaptureStructureClosure(new()));
            TimberbornOwnedStructureClosureResult result = default;
            _guard.TransferInventory(() => result = api.Synchronize(desired));
            return result;
        }
        finally { _operationActive = false; }
    }

    private IReadOnlyList<TimberbornOwnedStructureClosure> CaptureStructureClosure(
        List<TimberbornOwnedStructureClosure> closures)
    {
        const int minimumHeat = 5;
        var dangerous = Simulator is IFireSimSnapshotInspector inspector
            ? inspector.CaptureHotTargets(minimumHeat)
            : FireSimSnapshotInspection.HotTargets(Simulator.CaptureSnapshot(), minimumHeat);
        MarkStage("settle");
        Consumer.CaptureClosures(dangerous, closures);
        MarkStage("owners");
#if WILDFIRE_VERIFY_PROJECTION
        var history = Consumer.CopyHistoryDuringCapture();
        var bindings = Registry.CaptureBindings().Entities.ToDictionary(binding => binding.EntityId);
        var full = history.Owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody &&
                owner.Family is NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile)
            .Select(owner =>
            {
                if (!Damage.TryGetState(owner.TargetKey, out var state))
                    throw new InvalidOperationException("Retained structure lost its canonical damage state.");
                return new TimberbornOwnedStructureClosure(owner.EntityId, state.DamageTaken > 0,
                    dangerous.Contains(bindings[owner.EntityId].TargetId));
            }).ToArray();
        if (!closures.SequenceEqual(full))
            throw new InvalidOperationException("Structure closure differs from complete history.");
#endif
        return closures;
    }
}
