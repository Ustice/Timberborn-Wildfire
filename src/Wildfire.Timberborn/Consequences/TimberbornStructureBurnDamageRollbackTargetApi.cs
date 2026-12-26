using System.Runtime.CompilerServices;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.StatusSystem;
using Timberborn.TerrainPhysics;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public sealed class TimberbornStructureBurnDamageRollbackTargetApi :
    ITimberbornStructureBurnDamageRollbackTargetApi,
    ITimberbornStructureBurnRepairCompletionMaintenance,
    ITimberbornStructureBurningStatusMaintenance
{
    private readonly FireGrid _grid;
    private readonly IBlockService _blockService;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly StructureReconstruction _reconstruction;
    private readonly StructureConstructionProgress _progress;
    private readonly BurnedStructureMaterials _materials;
    private readonly Dictionary<string, int> _burnedStructureCellIndexByStableId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _lastConstructionMaterialStockByStableId = new(StringComparer.Ordinal);
    private readonly HashSet<string> _repairWaitingForMaterialsLoggedStableIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _restoredStructureTextureStableIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StructureBurningStatusBinding> _burningStatusTogglesByStableId =
        new(StringComparer.Ordinal);

    public TimberbornStructureBurnDamageRollbackTargetApi(
        FireGrid grid,
        IBlockService blockService,
        ITimberbornFireLogSink? logSink = null,
        TimberbornRuntimeBurnedTextureDeriver? textureDeriver = null,
        EntityService? entityService = null,
        ConstructionFactory? constructionFactory = null,
        ITerrainPhysicsService? terrainPhysicsService = null,
        TerrainDestroyer? terrainDestroyer = null)
    {
        _grid = grid;
        _blockService = blockService ?? throw new ArgumentNullException(nameof(blockService));
        _logSink = logSink ?? NullTimberbornFireLogSink.Instance;
        _reconstruction = new(grid, blockService, _logSink, entityService, constructionFactory,
            terrainPhysicsService, terrainDestroyer);
        _progress = new(_logSink);
        _materials = new(textureDeriver ?? new TimberbornRuntimeBurnedTextureDeriver(_logSink));
    }

    public TimberbornStructureBurnDamageTarget? ResolveTarget(
        TimberbornStructureBurnDamageConsequence consequence)
    {
        (int x, int y, int z) = _grid.FromIndex(consequence.CellIndex);
        Vector3Int coordinates = new(x, y, z);
        BlockObject? blockObject = ResolveStructureBlockObject(coordinates);
        if (blockObject is null || !blockObject.TryGetComponent<Building>(out var building))
        {
            return null;
        }

        bool canUseNativeConstructionRollback = CanEnterUnfinishedState(blockObject);
        bool canClose = canUseNativeConstructionRollback || StructureOccupancy.HasInterruptibleUse(blockObject);

        return new TimberbornStructureBurnDamageTarget(
            StableId: $"structure:{RuntimeHelpers.GetHashCode(blockObject)}",
            SpecId: blockObject.Name,
            CellIndex: consequence.CellIndex,
            ConstructionResources: TimberbornConstructionMaterials.Read(building.Spec),
            CanClose: canClose,
            CanApplyRollbackVisual: true,
            CanUseNativeConstructionRollback: canUseNativeConstructionRollback,
            CanRepairAfterDanger: canUseNativeConstructionRollback);
    }

    public TimberbornStructureBurnDamageApplyResult ApplyState(
        TimberbornStructureBurnDamageTarget target,
        TimberbornStructureBurnDamageApplyRequest request)
    {
        (int x, int y, int z) = _grid.FromIndex(target.CellIndex);
        Vector3Int coordinates = new(x, y, z);
        BlockObject? blockObject = ResolveStructureBlockObject(coordinates);
        var occupancy = blockObject is not null && request.ShouldClose
            ? StructureOccupancy.Interrupt(blockObject)
            : default;
        StructureReconstruction.Result? rebuilt = null;
        bool visualRollbackApplied = false;
        if (blockObject is not null && (request.ShouldApplyRollbackVisual || request.ShouldClose || request.RepairEligible))
        {
            if (target.CanUseNativeConstructionRollback && (request.ShouldClose || RequestsNativeConstructionPhase(request)))
                rebuilt = _reconstruction.TryRebuild(blockObject, target);

            // Everything after native replacement must follow the new block, even at the same coordinates.
            if (rebuilt is { } replacement) blockObject = replacement.Block;
            var site = rebuilt?.Site ?? _reconstruction.TryGetConstructionSite(blockObject, coordinates);
            visualRollbackApplied = ApplyToActiveBlock(blockObject, site, target, request, rebuilt);
        }

        bool enteredUnfinishedState = rebuilt.HasValue;
        bool closed = request.ShouldClose &&
            target.CanClose &&
            blockObject is not null &&
            (enteredUnfinishedState || blockObject.IsUnfinished || occupancy.Interrupted > 0);
        if (closed)
        {
            LogStructureClosed(
                target,
                enteredUnfinishedState,
                blockObject?.IsUnfinished == true,
                occupancy);
            LogWorkerExposureUnavailable(target, occupancy);
        }

        bool nativeConstructionRollbackFailed = target.CanUseNativeConstructionRollback &&
            RequestsNativeConstructionPhase(request) &&
            !enteredUnfinishedState;
        if (nativeConstructionRollbackFailed)
        {
            throw new InvalidOperationException(
                $"Structure burn damage rollback failed to enter native construction phase for {target.SpecId} at cell {target.CellIndex}.");
        }

        if (request.ShouldClose && !closed && target.CanUseNativeConstructionRollback)
        {
            throw new InvalidOperationException(
                $"Structure burn damage rollback failed to close {target.SpecId} at cell {target.CellIndex}.");
        }

        return new TimberbornStructureBurnDamageApplyResult(
            Closed: closed,
            VisualRollbackApplied: visualRollbackApplied,
            ConstructionPhaseEntered: enteredUnfinishedState,
            RepairEligible: request.RepairEligible);
    }

    private bool ApplyToActiveBlock(BlockObject block, ConstructionSite? site,
        TimberbornStructureBurnDamageTarget target, TimberbornStructureBurnDamageApplyRequest request,
        StructureReconstruction.Result? rebuilt)
    {
        SynchronizeBurningStatus(block, target, request.RepairBlocked);
        float remaining = CalculateRemainingConstructionFraction(request);
        bool damageSite = request.RepairBlocked &&
            ShouldSynchronizeConstructionState(request, rebuilt.HasValue, target.CanUseNativeConstructionRollback);
        int removed = damageSite ? _progress.SynchronizeConstructionMaterials(site, target, remaining) : 0;
        int stock = StructureConstructionProgress.TotalConstructionMaterialStock(site, target);
        if (request.RepairBlocked)
        {
            _burnedStructureCellIndexByStableId[target.StableId] = target.CellIndex;
            _lastConstructionMaterialStockByStableId[target.StableId] = stock;
            _repairWaitingForMaterialsLoggedStableIds.Remove(target.StableId);
            _restoredStructureTextureStableIds.Remove(target.StableId);
        }

        bool reset = damageSite && target.CanRepairAfterDanger &&
            StructureConstructionProgress.TrySetConstructionProgress(site, remaining);
        int burned = request.ShouldApplyRollbackVisual ? _materials.ApplyBurnedTextures(block, target.SpecId) : 0;
        if (burned > 0) _burnedStructureCellIndexByStableId[target.StableId] = target.CellIndex;
        if (request.RepairEligible) UpdateRepair(block, target, stock);

        bool scorched = burned > 0 || BurnedStructureMaterials.HasBurnedTextures(block);
        LogRollbackVisual(target, request, rebuilt.HasValue, removed, reset, burned, rebuilt?.RebuiltDependents ?? 0);
        return rebuilt.HasValue || removed > 0 || scorched;
    }

    private void UpdateRepair(BlockObject block, TimberbornStructureBurnDamageTarget target, int stock)
    {
        SynchronizeBurningStatus(block, target, isBurning: false);
        int previous = _lastConstructionMaterialStockByStableId.GetValueOrDefault(target.StableId, stock);
        if ((stock > previous || stock > 0) && _restoredStructureTextureStableIds.Add(target.StableId))
        {
            int restored = _materials.RestoreBurnedTextures(block);
            LogRepairUnlocked(target, restored, previous, stock);
            _lastConstructionMaterialStockByStableId[target.StableId] = stock;
        }
        else if (_repairWaitingForMaterialsLoggedStableIds.Add(target.StableId))
        {
            LogRepairWaitingForMaterials(target, previous, stock);
        }
    }

    public int RestoreRepairCompletedStructures()
    {
        if (_burnedStructureCellIndexByStableId.Count == 0) return 0;
        StructureRepairCompletion[] completedStructures = _burnedStructureCellIndexByStableId
            .Select(entry => new StructureRepairCompletion(
                StableId: entry.Key,
                CellIndex: entry.Value,
                BlockObject: ResolveBlockObject(entry.Value)))
            .Where(static completion => completion.BlockObject?.IsFinished == true)
            .ToArray();
        // Finish every restoration before retiring any of the repair records.
        int restoredMaterialCount = completedStructures.Sum(RestoreRepairCompletedStructure);
        foreach (var completion in completedStructures)
        {
            string stableId = completion.StableId;
            _burnedStructureCellIndexByStableId.Remove(stableId);
            _lastConstructionMaterialStockByStableId.Remove(stableId);
            _repairWaitingForMaterialsLoggedStableIds.Remove(stableId);
            _restoredStructureTextureStableIds.Remove(stableId);
            if (_burningStatusTogglesByStableId.Remove(stableId, out var binding))
                binding.StatusToggle.Deactivate();
        }
        return restoredMaterialCount;
    }

    public int SynchronizeBurningStatuses(IReadOnlyCollection<string> activeRepairBlockedStableIds)
    {
        HashSet<string> activeStableIds = activeRepairBlockedStableIds.ToHashSet(StringComparer.Ordinal);
        // Deactivation can run native callbacks. Snapshot the bindings first.
        var inactive = _burningStatusTogglesByStableId.Where(pair => !activeStableIds.Contains(pair.Key)).ToArray();
        foreach (var pair in inactive) pair.Value.StatusToggle.Deactivate();
        foreach (var pair in inactive) _burningStatusTogglesByStableId.Remove(pair.Key);
        if (inactive.Length > 0)
        {
            _logSink.Info(
                "wildfire_timberborn_structure_burning_status_synchronized " +
                $"active_repair_blocked={activeStableIds.Count} " +
                $"deactivated={inactive.Length}");
        }

        return inactive.Length;
    }

    private int RestoreRepairCompletedStructure(StructureRepairCompletion completion)
    {
        if (completion.BlockObject is null)
        {
            return 0;
        }

        int restoredMaterialCount = _materials.RestoreBurnedTextures(completion.BlockObject);
        _logSink.Info(
            "wildfire_timberborn_structure_repair_completed_visual_restored " +
            $"stable_id={TimberbornLog.FormatToken(completion.StableId)} " +
            $"cell={completion.CellIndex} " +
            $"restored_materials={restoredMaterialCount}");
        return restoredMaterialCount;
    }

    private BlockObject? ResolveBlockObject(int cellIndex)
    {
        (int x, int y, int z) = _grid.FromIndex(cellIndex);
        Vector3Int coordinates = new(x, y, z);
        return ResolveStructureBlockObject(coordinates);
    }

    private BlockObject? ResolveStructureBlockObject(Vector3Int coordinates)
    {
        return _blockService
            .GetObjectsWithComponentAt<BlockObject>(coordinates)
            .Where(static candidate => !IsInfrastructureLikeName(candidate.Name))
            .Where(static candidate => !IsRecoverableGoodStackName(candidate.Name))
            .OrderBy(static candidate => RuntimeHelpers.GetHashCode(candidate))
            .FirstOrDefault();
    }

    private readonly record struct StructureRepairCompletion(
        string StableId,
        int CellIndex,
        BlockObject? BlockObject);

    public static bool RequestsNativeConstructionPhase(TimberbornStructureBurnDamageApplyRequest request)
    {
        return request.ShouldApplyRollbackVisual &&
            request.RollbackStage is (
                TimberbornStructureBurnRollbackStage.PartialConstruction or
                TimberbornStructureBurnRollbackStage.Unfinished);
    }

    public static bool IsDistrictCenterName(string name) => StructureReconstruction.IsDistrictCenterName(name);

    public static bool IsStorageLikeName(string name)
    {
        return name.Contains("Warehouse", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Storage", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Stockpile", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Pile", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Tank", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsRecoverableGoodStackName(string name)
    {
        return name.Contains("RecoveredGoodStack", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("RecoverableGoodStack", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("GoodStack", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("GoodStack(", StringComparison.OrdinalIgnoreCase);
    }

    private void LogStructureClosed(
        TimberbornStructureBurnDamageTarget target,
        bool enteredUnfinishedState,
        bool isUnfinished,
        StructureOccupancy occupancy)
    {
        string closureKind = enteredUnfinishedState
            ? "native_unfinished"
            : isUnfinished
                ? "already_unfinished"
                : "workers_interrupted";
        _logSink.Info(
            "wildfire_timberborn_structure_closed " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"target={TimberbornLog.FormatToken(target.SpecId)} " +
            $"closure={closureKind} " +
            $"construction_phase_entered={enteredUnfinishedState} " +
            $"assigned_workers_before={occupancy.AssignedWorkerCount} " +
            $"assigned_workers_interrupted={occupancy.Interrupted} " +
            $"enterers_inside_before={occupancy.EnterersInsideCount}");
    }

    private void LogWorkerExposureUnavailable(
        TimberbornStructureBurnDamageTarget target,
        StructureOccupancy occupancy)
    {
        _logSink.Info(
            "wildfire_timberborn_structure_worker_exposure " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"target={TimberbornLog.FormatToken(target.SpecId)} " +
            $"candidate_count={occupancy.CandidateCount} " +
            $"assigned_workers={occupancy.AssignedWorkerCount} " +
            $"enterers_inside={occupancy.EnterersInsideCount} " +
            "status=skipped_worker_exposure");
    }

    private static bool CanEnterUnfinishedState(BlockObject blockObject)
    {
        if (IsDistrictCenterName(blockObject.Name) ||
            IsStorageLikeName(blockObject.Name) ||
            IsRecoverableGoodStackName(blockObject.Name))
        {
            return false;
        }

        try
        {
            return blockObject.IsFinished;
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"Cannot determine unfinished rollback eligibility for {blockObject.Name}.",
                exception);
        }
    }

    public static bool ShouldRemoveConstructionMaterials(TimberbornStructureBurnDamageApplyRequest request)
    {
        return request.ShouldApplyRollbackVisual && request.RepairBlocked;
    }

    public static bool ShouldSynchronizeConstructionState(
        TimberbornStructureBurnDamageApplyRequest request,
        bool enteredUnfinishedState)
    {
        return ShouldSynchronizeConstructionState(
            request,
            enteredUnfinishedState,
            canUseNativeConstructionRollback: true);
    }

    public static bool ShouldSynchronizeConstructionState(
        TimberbornStructureBurnDamageApplyRequest request,
        bool enteredUnfinishedState,
        bool canUseNativeConstructionRollback)
    {
        return enteredUnfinishedState || (canUseNativeConstructionRollback && request.ShouldApplyRollbackVisual);
    }

    public static float CalculateRemainingConstructionFraction(TimberbornStructureBurnDamageApplyRequest request)
    {
        if (request.DamageCapacity <= 0)
        {
            return 0f;
        }

        float damageFraction = Math.Clamp((float)request.DamageTaken / request.DamageCapacity, 0f, 1f);
        return Math.Clamp(1f - damageFraction, 0f, 1f);
    }

    public static int CalculateRequiredConstructionMaterialAmount(int originalAmount, float remainingConstructionFraction) =>
        StructureConstructionProgress.CalculateRequiredConstructionMaterialAmount(originalAmount, remainingConstructionFraction);

    private void SynchronizeBurningStatus(
        BlockObject blockObject,
        TimberbornStructureBurnDamageTarget target,
        bool isBurning)
    {
        if (!blockObject.TryGetComponent(out StatusSubject statusSubject))
        {
            return;
        }

        StatusToggle statusToggle = GetOrCreateBurningStatusToggle(target.StableId, statusSubject);
        if (isBurning)
        {
            statusToggle.Activate();
            return;
        }

        statusToggle.Deactivate();
    }

    private StatusToggle GetOrCreateBurningStatusToggle(string stableId, StatusSubject statusSubject)
    {
        if (_burningStatusTogglesByStableId.TryGetValue(stableId, out StructureBurningStatusBinding binding) &&
            ReferenceEquals(binding.StatusSubject, statusSubject))
        {
            return binding.StatusToggle;
        }

        StatusToggle createdStatusToggle = StatusToggle.CreatePriorityStatusWithFloatingIcon(
            "WildfireBurningStatus",
            "Building is burning",
            delayInHours: 0f);
        statusSubject.RegisterStatus(createdStatusToggle);
        _burningStatusTogglesByStableId[stableId] = new StructureBurningStatusBinding(
            statusSubject,
            createdStatusToggle);
        return createdStatusToggle;
    }

    private readonly record struct StructureBurningStatusBinding(
        StatusSubject StatusSubject,
        StatusToggle StatusToggle);

    private void LogRollbackVisual(
        TimberbornStructureBurnDamageTarget target,
        TimberbornStructureBurnDamageApplyRequest request,
        bool enteredUnfinishedState,
        int removedConstructionMaterialCount,
        bool resetConstructionProgress,
        int burnedMaterialCount,
        int overlappingPathConstructionPhaseCount)
    {
        _logSink.Info(
            "wildfire_timberborn_structure_burned_visual_applied " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"target={TimberbornLog.FormatToken(target.SpecId)} " +
            $"stage={TimberbornLog.FormatToken(request.RollbackStage.ToString())} " +
            $"entered_unfinished={enteredUnfinishedState} " +
            $"construction_materials_removed={removedConstructionMaterialCount} " +
            $"repair_blocked={request.RepairBlocked} " +
            $"construction_progress_reset={resetConstructionProgress} " +
            $"overlapping_paths_rebuilt_unfinished={overlappingPathConstructionPhaseCount} " +
            $"materials={burnedMaterialCount}");
    }

    private void LogRepairUnlocked(
        TimberbornStructureBurnDamageTarget target,
        int restoredMaterialCount,
        int previousConstructionMaterialStock,
        int constructionMaterialStock)
    {
        _logSink.Info(
            "wildfire_timberborn_structure_repair_unlocked " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"target={TimberbornLog.FormatToken(target.SpecId)} " +
            $"restored_materials={restoredMaterialCount} " +
            $"previous_construction_materials={previousConstructionMaterialStock} " +
            $"construction_materials={constructionMaterialStock}");
    }

    private void LogRepairWaitingForMaterials(
        TimberbornStructureBurnDamageTarget target,
        int previousConstructionMaterialStock,
        int constructionMaterialStock)
    {
        _logSink.Info(
            "wildfire_timberborn_structure_repair_waiting_for_materials " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"target={TimberbornLog.FormatToken(target.SpecId)} " +
            $"previous_construction_materials={previousConstructionMaterialStock} " +
            $"construction_materials={constructionMaterialStock}");
    }

    private static bool IsInfrastructureLikeName(string name)
    {
        return name.Contains("Path", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Platform", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Bridge", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Stair", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Power", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Shaft", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Dam", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Levee", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Floodgate", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Dynamite", StringComparison.OrdinalIgnoreCase);
    }
}
