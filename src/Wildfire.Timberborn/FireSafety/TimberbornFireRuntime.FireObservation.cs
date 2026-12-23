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

    private void ClearFieldObservations()
    {
        _observedCellsReader = null;
        _observedTransportReader = null;
        _fireObservedSystem = null;
        _fireObservedRevision = -1;
        _fireObservation = null;
        _ashGrowthField = null;
        _ashGrowthObservation = null;
    }

    internal long FireObservationRevision => _resources.FieldRevision;
    internal bool FireResponseEnabled => IsAutoDispatchEnabled() && !_resources.IsIndeterminate;

    internal Func<int, BurnMaterial>? CreateBurnMaterialReader()
    {
        if (_ownedSession is not { } session || !ReferenceEquals(session.Simulator, _fireSystem?.Simulator))
            return null;
        var read = session.Simulator.CreateBurnMaterialReader();
        Func<int, FireSimMaterialIdentity, bool> settled = session.Simulator.OwnsSettledCell;
        return index => session.Registry.DesiredCells.TryGetValue(index, out var material)
            ? material.ReviewBurnMaterial(read(index), settled)
            : new BurnMaterial(read(index), false);
    }

    // Occupancy alone cannot authorize ignition. A replacement can be standing
    // over fuel that still belongs to its predecessor until the next handoff.
    internal TimberbornResolvedMaterialCell? SettledMaterialAt(int index, Guid? requiredOwner = null)
    {
        if (_ownedSession is not { } session || !session.Registry.DesiredCells.TryGetValue(index, out var material) ||
            material.IdentityFor(requiredOwner) is not { } identity ||
            !session.Simulator.OwnsSettledCell(index, identity)) return null;
        return material;
    }

    // Hover must never trigger a GPU read or copy the world. If the solver
    // is between publications, leave the preview blank until the next frame.
    internal bool TryPeekBurnField(out FireGrid grid, out ReadOnlySpan<ushort> cells)
    {
        grid = default;
        cells = default;
        if (!FireResponseEnabled || !FieldWorldReady() || _ownedSession is not { } session ||
            !ReferenceEquals(session.Simulator, _fireSystem?.Simulator) || CurrentGrid() is not { } current)
            return false;
        grid = current;
        cells = session.Simulator.SettledFireCells();
        return cells.Length == grid.CellCount;
    }

    internal IgnitionFootprint ReadIgnitionFootprint(Guid owner, BlockObject block, FireGrid grid)
    {
        var cells = new List<int>();
        foreach (var p in TimberbornEntityComponentCells.OccupiedCoordinates(block))
        {
            if (!TimberbornEntityComponentCells.IsInsideGrid(p, grid)) continue;
            int index = grid.ToIndex(p.x, p.y, p.z);
            if (SettledMaterialAt(index, owner) is not null) cells.Add(index);
        }
        return new(owner, block.Coordinates.z, cells);
    }

    internal SelectedFireCondition ReadSelectedFireCondition(Guid entity, BlockObject block)
    {
        if (_ownedSession is null || !TryObserveFireField(out var field)) return default;
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        var condition = new SelectedFireCondition();
        foreach (var p in TimberbornEntityComponentCells.OccupiedCoordinates(block))
        {
            if (!TimberbornEntityComponentCells.IsInsideGrid(p, grid)) return default;
            int i = grid.ToIndex(p.x, p.y, p.z);
            if (SettledMaterialAt(i, entity) is not { } material) return default;
            condition.Include(field.Cells[i], material.PackedDefinition, p.z > block.Coordinates.z,
                material.HasSameEntityStorageComposite);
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
                compute.TryObserveSettledField(out var cells, out var transport)
                ? new FireFieldObservation(system.Width!.Value, system.Height!.Value, system.Depth!.Value, cells, transport)
                : new FireFieldObservation(system.Width!.Value, system.Height!.Value, system.Depth!.Value,
                    cellsReader.ReadFireCells(), transportReader.ReadTransportFields());
            // Readers may call host code. Never label old fields with a newer world or revision.
            if (!FieldWorldReady() || !ReferenceEquals(system, _fireSystem) || revision != _resources.FieldRevision ||
                !ReferenceEquals(cellsReader, _observedCellsReader) || !ReferenceEquals(transportReader, _observedTransportReader))
                return false;
            RefreshAshGrowthField(system, observed);
            _fireObservation = observed;
            _fireObservedSystem = system;
            _fireObservedRevision = revision;
        }
        if (_fireObservation is null) return false;
        field = _fireObservation;
        return true;
    }

    private bool FieldWorldReady() => !_resources.IsIndeterminate &&
        InitializationState == TimberbornRuntimeInitializationState.Ready && _fireSystem is not null;
}
