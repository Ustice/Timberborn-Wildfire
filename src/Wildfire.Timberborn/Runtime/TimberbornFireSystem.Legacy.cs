using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

// Cell imports for saves predating native material ownership. New settlements attach an owned world.
public sealed partial class TimberbornFireSystem
{
    public void Initialize(FireGrid grid, IEnumerable<TimberbornCellSource> sources)
    {
        TimberbornCellSource[] sourceValues = (sources ?? throw new ArgumentNullException(nameof(sources))).ToArray();
        InitializeLegacy(grid, sourceValues, _cellMapper.CreateMaterialFields(grid, sourceValues));
    }

    public void Initialize(
        FireGrid grid,
        IEnumerable<TimberbornCellSource> sources,
        ReadOnlySpan<WildfireMaterialField> materialFields)
    {
        if (sources is null)
        {
            throw new ArgumentNullException(nameof(sources));
        }

        InitializeLegacy(grid, sources.ToArray(), materialFields);
    }

    private ushort[] InitializeLegacy(
        FireGrid grid,
        TimberbornCellSource[] sourceValues,
        ReadOnlySpan<WildfireMaterialField> materialFields)
    {
        if (_simulatorFactory is null)
        {
            throw new InvalidOperationException("Timberborn fire system was constructed with an existing simulator and cannot initialize another one.");
        }

        ushort[] initialCells = _cellMapper.CreateInitialCells(grid, sourceValues);
        DisposeSimulator();
        _fireSimulator = _simulatorFactory.Create(grid, initialCells, materialFields);
        _grid = grid;
        _importedTargets = CreateImportedTargets(grid, initialCells, materialFields);
        _contaminationFireSummary = TimberbornContaminationFireConsequenceTelemetry.Summarize(
            grid,
            sourceValues,
            _importedTargets);
        _registeredChangeCountSinceLastDispatch = 0;
        ActiveQa?.Reset();
        LastTick = 0;
        LastDeltaCount = 0;
        _deltaConsumer.Reset();
        LastPersistentRestoreNoLiveFuelCellsCleared = 0;
        _logSink.Info(
            $"wildfire_timberborn_initialized width={grid.Width} height={grid.Height} depth={grid.Depth} cell_count={grid.CellCount}");
        if (!Equals(_contaminationFireSummary, TimberbornContaminationFireConsequenceSummary.Empty))
        {
            _logSink.Info(_contaminationFireSummary.ToLogToken());
        }

        return initialCells;
    }

    public void InitializeFromPersistentFireSimState(
        FireGrid grid,
        IEnumerable<TimberbornCellSource> sources,
        ReadOnlySpan<WildfireMaterialField> materialFields,
        TimberbornFireSimPersistenceSnapshot snapshot)
    {
        if (sources is null)
        {
            throw new ArgumentNullException(nameof(sources));
        }

        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        // The same live occupancy seeds the simulator and determines which saved fires can survive.
        ushort[] liveCells = InitializeLegacy(grid, sources.ToArray(), materialFields);
        if (snapshot.Width != grid.Width ||
            snapshot.Height != grid.Height ||
            snapshot.Depth != grid.Depth ||
            snapshot.Cells.Count != grid.CellCount)
        {
            _logSink.Warning(
                "wildfire_timberborn_firesim_persistence_skipped " +
                "reason=dimension_mismatch " +
                $"saved={snapshot.Width}x{snapshot.Height}x{snapshot.Depth} " +
                $"current={grid.Width}x{grid.Height}x{grid.Depth}");
            return;
        }

        if (_fireSimulator is not ITimberbornFireSimPersistenceState persistenceState)
        {
            _logSink.Warning(
                "wildfire_timberborn_firesim_persistence_skipped " +
                "reason=snapshot_missing");
            return;
        }

        var restored = ReconcilePersistentState(snapshot, liveCells, materialFields, out int clearedCellCount);
        persistenceState.RestoreFireSimState(restored);
        LastTick = restored.Tick;
        LastDeltaCount = 0;
        LastPersistentRestoreNoLiveFuelCellsCleared = clearedCellCount;
        _logSink.Info(
            "wildfire_timberborn_firesim_persistence_restored " +
            $"tick={restored.Tick} " +
            $"cell_count={restored.Cells.Count} " +
            $"no_live_fuel_cells_cleared={clearedCellCount}");
    }

    private static TimberbornFireSimPersistenceSnapshot ReconcilePersistentState(
        TimberbornFireSimPersistenceSnapshot snapshot,
        ReadOnlySpan<ushort> liveCells,
        ReadOnlySpan<WildfireMaterialField> materialFields,
        out int clearedCellCount)
    {
        clearedCellCount = 0;
        var cells = new ushort[snapshot.Cells.Count];
        for (int index = 0; index < cells.Length; index++)
        {
            ushort saved = snapshot.Cells[index];
            cells[index] = ReconcilePersistentCell(saved, liveCells[index], materialFields[index]);
            if (cells[index] != saved) clearedCellCount++;
        }

        return snapshot with { Cells = cells };
    }

    private static ushort ReconcilePersistentCell(
        ushort savedCell,
        ushort currentImportCell,
        WildfireMaterialField currentMaterialField)
    {
        if (IsLiveFuelMaterial(currentMaterialField.State.MaterialClass) &&
            PackedCell.Fuel(currentImportCell) > 0 &&
            PackedCell.Flammability(currentImportCell) > 0 &&
            PackedCell.Terrain(currentImportCell) > 0)
        {
            return savedCell;
        }

        // Native occupancy owns fuel, while residual heat and wetness survive independently.
        return PackedCell.Pack(
            PackedCell.Fuel(currentImportCell),
            PackedCell.Heat(savedCell),
            PackedCell.Flammability(currentImportCell),
            PackedCell.Water(savedCell),
            PackedCell.Terrain(currentImportCell),
            burningLevel: 0);
    }

    private static bool IsLiveFuelMaterial(WildfireMaterialClass materialClass)
    {
        return materialClass is WildfireMaterialClass.Tree or
            WildfireMaterialClass.Vegetation or
            WildfireMaterialClass.Crop or
            WildfireMaterialClass.Building or
            WildfireMaterialClass.Storage or
            // An unknown body contributes zero, but known goods in its output inventory can
            // supply the packed fuel checked above. Reload must not refill that spent stock.
            WildfireMaterialClass.Unknown;
    }

    private static TimberbornImportedFieldTarget[] CreateImportedTargets(
        FireGrid grid,
        ReadOnlySpan<ushort> initialCells,
        ReadOnlySpan<WildfireMaterialField> materialFields)
    {
        // Allocate exactly the occupied targets. Most of a tall map can be empty air.
        int count = 0;
        for (int index = 0; index < grid.CellCount; index++)
        {
            if (materialFields[index].State.MaterialClass != WildfireMaterialClass.Empty) count++;
        }

        var targets = new TimberbornImportedFieldTarget[count];
        int next = 0;
        for (int index = 0; index < grid.CellCount; index++)
        {
            var field = materialFields[index];
            if (field.State.MaterialClass == WildfireMaterialClass.Empty) continue;
            var (x, y, z) = grid.FromIndex(index);
            targets[next++] = new TimberbornImportedFieldTarget(
                index, x, y, z, field.State.MaterialClass, field.TargetId, initialCells[index],
                field.State.SoilContamination);
        }

        return targets;
    }
}
