using Timberborn.BlockSystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly NativeResourceCoordinator _resources;
    private TimberbornFireSystem? _fireObservedSystem;
    private long _fireObservedRevision = -1;
    private FireFieldObservation? _fireObservation;
    private ITimberbornCellFieldReader? _observedCellsReader;
    private ITimberbornTransportFieldReader? _observedTransportReader;
    internal long FireObservationRevision => _resources.FieldRevision;
    internal bool FireResponseEnabled => IsAutoDispatchEnabled() && !_resources.IsIndeterminate;

    internal Func<int, uint>? CreateBurnMaterialReader() =>
        (_fireSystem?.Simulator as TimberbornComputeFireSimulator)?.CreateBurnMaterialReader();

    internal SelectedFireCondition ReadSelectedFireCondition(Guid entity, BlockObject block)
    {
        var session = _ownedSession;
        if (session is null || !TryObserveFireField(out var field)) return default;
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        var condition = new SelectedFireCondition();
        foreach (var p in TimberbornEntityComponentCells.OccupiedCoordinates(block))
        {
            if (!TimberbornEntityComponentCells.IsInsideGrid(p, grid)) return default;
            int i = grid.ToIndex(p.x, p.y, p.z);
            // A stack and its building can share one cell. A combined reading
            // would attribute stored goods to the building, so omit it.
            if (!session.Registry.DesiredCells.TryGetValue(i, out var material) ||
                material.HasSameEntityStorageComposite || material.Owner is not { } owner ||
                owner.EntityId != entity || !session.Simulator.OwnsSettledCell(i, new(owner.TargetId, owner.SlotId)))
                return default;
            condition.Include(field.Cells[i], material.PackedDefinition, p.z > block.Coordinates.z);
        }
        return condition;
    }

    internal bool TryObserveFireField(out FireFieldObservation field)
    {
        field = null!;
        if (!FieldWorldReady()) return false;
        var system = _fireSystem!;
        long revision = _resources.FieldRevision;
        if (_fireObservedSystem != system || _fireObservedRevision != revision)
        {
            var cellsReader = _observedCellsReader;
            var transportReader = _observedTransportReader;
            if (cellsReader is null || transportReader is null) return false;
            bool paired = ReferenceEquals(cellsReader, transportReader) && ReferenceEquals(cellsReader, system.Simulator);
            var observed = paired && cellsReader is TimberbornComputeFireSimulator compute &&
                compute.TryCopySettledObservation(out var cells, out var transport)
                ? new FireFieldObservation(system.Width!.Value, system.Height!.Value, system.Depth!.Value, cells, transport)
                : new FireFieldObservation(system.Width!.Value, system.Height!.Value, system.Depth!.Value,
                    cellsReader.ReadFireCells(), transportReader.ReadTransportFields());
            // Readers may call host code. Never label old fields with a newer world or revision.
            if (!FieldWorldReady() || !ReferenceEquals(system, _fireSystem) || revision != _resources.FieldRevision ||
                !ReferenceEquals(cellsReader, _observedCellsReader) || !ReferenceEquals(transportReader, _observedTransportReader))
                return false;
            _fireObservation = observed;
            _fireObservedSystem = system;
            _fireObservedRevision = revision;
            _ashGrowthField = null;
            _ashGrowthObservation = null;
        }
        if (_fireObservation is null) return false;
        field = _fireObservation;
        return true;
    }

    private bool FieldWorldReady() => !_resources.IsIndeterminate &&
        InitializationState == TimberbornRuntimeInitializationState.Ready && _fireSystem is not null;
}
