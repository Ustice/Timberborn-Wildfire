using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
{
    /// <summary>Full-loss reconstruction. The old owner retires through subsequent native reconciliation.</summary>
    public Guid RebuildDestroyedStructure(int cellIndex, ITimberbornOwnedStructureRebuildApi api)
    {
        if (api is null) throw new ArgumentNullException(nameof(api));
        RequireUsable(); _operationActive = true;
        try
        {
            var prepared = _guard.CaptureAtRest(() =>
            {
                var simulation = Simulator.CaptureSnapshot();
                if (cellIndex < 0 || cellIndex >= simulation.Grid.CellCount || simulation.TargetIds[cellIndex] == 0)
                    throw new ArgumentException("Reconstruction requires an active owned structure cell.");
                var binding = Registry.CaptureBindings().Entities.Single(item => item.TargetId == simulation.TargetIds[cellIndex]);
                var owner = Consumer.CopyHistoryDuringCapture().Owners.Single(item => item.EntityId == binding.EntityId);
                if (owner.Retention != OwnedBodyRetention.RetainedBody ||
                    owner.Family is not (NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile) ||
                    !Damage.TryGetState(owner.TargetKey, out var state) || !state.IsFullyDamaged)
                    throw new InvalidOperationException("Full-cost reconstruction requires a fully damaged retained structure.");
                for (int index = 0; index < simulation.Grid.CellCount; index++)
                    if (simulation.TargetIds[index] == binding.TargetId &&
                        (PackedCell.BurningLevel(simulation.Cells[index]) > 0 || PackedCell.Heat(simulation.Cells[index]) >= 5))
                        throw new InvalidOperationException("Reconstruction must wait until every owned structure cell is safe.");
                return (Original: owner.EntityId, Create: api.Prepare(new(owner.EntityId, owner.Profile!)));
            });
            Guid replacement = Guid.Empty;
            _guard.TransferInventory(() =>
            {
                replacement = prepared.Create();
                if (replacement == Guid.Empty || replacement == prepared.Original)
                    throw new InvalidOperationException("Reconstruction did not return a distinct native owner.");
            });
            return replacement;
        }
        finally { _operationActive = false; }
    }
}
