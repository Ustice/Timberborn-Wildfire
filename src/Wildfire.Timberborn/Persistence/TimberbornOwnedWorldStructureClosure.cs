using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
    internal TimberbornOwnedStructureClosureResult SynchronizeRuntimeStructureClosure(
        ITimberbornOwnedStructureClosureApi api, NativeResourceCoordinator resources)
    {
        if (api is null) throw new ArgumentNullException(nameof(api));
        RequireAvailable();
        if (!ReferenceEquals(_guard, resources)) throw new InvalidOperationException("Owned closure requires the shared coordinator.");
        resources.RequireAttachedSimulator(Simulator);
        _operationActive = true;
        try
        {
            var desired = resources.CaptureDuringDispatch(CaptureStructureClosure);
            TimberbornOwnedStructureClosureResult result = default;
            resources.TransferInventory(() => result = api.Synchronize(desired));
            return result;
        }
        finally { _operationActive = false; }
    }

    /// <summary>Explicit publication after staging, or after a completed step. Restore staging has no native effects.</summary>
    public TimberbornOwnedStructureClosureResult SynchronizeStructureClosure(ITimberbornOwnedStructureClosureApi api)
    {
        if (api is null) throw new ArgumentNullException(nameof(api));
        RequireUsable();
        _operationActive = true;
        try
        {
            var desired = _guard.CaptureAtRest(CaptureStructureClosure);
            TimberbornOwnedStructureClosureResult result = default;
            _guard.TransferInventory(() => result = api.Synchronize(desired));
            return result;
        }
        finally { _operationActive = false; }
    }

    private IReadOnlyList<TimberbornOwnedStructureClosure> CaptureStructureClosure()
    {
        var history = Consumer.CopyHistoryDuringCapture();
        var simulation = Simulator.CaptureSnapshot();
        var bindings = Registry.CaptureBindings().Entities.ToDictionary(binding => binding.EntityId);
        var dangerous = new HashSet<uint>();
        for (int index = 0; index < simulation.Cells.Length; index++)
            if (simulation.TargetIds[index] != 0 &&
                (PackedCell.BurningLevel(simulation.Cells[index]) > 0 || PackedCell.Heat(simulation.Cells[index]) >= 5))
                dangerous.Add(simulation.TargetIds[index]);
        return history.Owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody &&
                owner.Family is NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile)
            .Select(owner =>
            {
                if (!Damage.TryGetState(owner.TargetKey, out var state))
                    throw new InvalidOperationException("Retained structure lost its canonical damage state.");
                return new TimberbornOwnedStructureClosure(owner.EntityId, state.DamageTaken > 0,
                    dangerous.Contains(bindings[owner.EntityId].TargetId));
            }).ToArray();
    }
}
