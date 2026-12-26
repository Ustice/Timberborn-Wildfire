using System.Runtime.CompilerServices;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.TerrainPhysics;
using Timberborn.Workshops;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

// Legacy saves can replace a finished block. Capture the entire stack before the first
// deletion and return the actual replacement so later writes never target the old block.
internal sealed class StructureReconstruction
{
    private readonly FireGrid _grid;
    private readonly IBlockService _blockService;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly EntityService? _entityService;
    private readonly ConstructionFactory? _constructionFactory;
    private readonly ITerrainPhysicsService? _terrainPhysicsService;
    private readonly TerrainDestroyer? _terrainDestroyer;

    internal StructureReconstruction(
        FireGrid grid, IBlockService blockService, ITimberbornFireLogSink logSink,
        EntityService? entityService, ConstructionFactory? constructionFactory,
        ITerrainPhysicsService? terrainPhysicsService, TerrainDestroyer? terrainDestroyer)
    {
        _grid = grid;
        _blockService = blockService;
        _logSink = logSink;
        _entityService = entityService;
        _constructionFactory = constructionFactory;
        _terrainPhysicsService = terrainPhysicsService;
        _terrainDestroyer = terrainDestroyer;
    }

    internal readonly record struct Result(BlockObject Block, ConstructionSite? Site, int RebuiltDependents);

    internal Result? TryRebuild(BlockObject blockObject, TimberbornStructureBurnDamageTarget target)
    {
        try
        {
            if (blockObject.IsUnfinished)
                return new(blockObject, TryGetConstructionSite(blockObject, blockObject.Coordinates), 0);
            if (!blockObject.IsFinished) return null;

            if (_entityService is null || _constructionFactory is null)
            {
                throw new InvalidOperationException("Native construction rebuild requires Timberborn entity and construction services.");
            }

            TimberbornConstructionRebuild rebuild = TimberbornConstructionRebuild.Prepare(blockObject);
            RuntimeSettings runtimeSettingsSnapshot = CaptureRuntimeSettings(blockObject);
            CollapsePlan collapsePlan = PrepareCollapse(blockObject);
            OverlappingPathRebuild[] overlappingPathInfrastructure = collapsePlan.Dependents.Length == 0
                ? ResolveOverlappingPathInfrastructure(blockObject)
                    .Select(path => new OverlappingPathRebuild(path, TimberbornConstructionRebuild.Prepare(path)))
                    .ToArray()
                : Array.Empty<OverlappingPathRebuild>();
            bool isDistrictCenter = IsDistrictCenterName(blockObject.Name) || IsDistrictCenterName(target.SpecId);
            object? districtUpdater = isDistrictCenter
                ? ResolveDistrictUpdater(ResolveDistrictService(blockObject))
                : null;

            // Resolve every creation request and required service before mutating the world.
            // Native creation itself can still fail; this is preflight, not a transaction.
            int disabledRecoverableGoodProviders = DisableRecoverableGoodProviders(blockObject);
            CollapseResult structuralCollapse = ApplyCollapse(collapsePlan, target);
            _entityService.Delete(blockObject);
            if (districtUpdater is not null)
            {
                FlushDistrictRemoval(districtUpdater);
            }

            var rebuiltBlockObject = rebuild.CreateUnfinished(_constructionFactory);
            var site = TryGetConstructionSite(rebuiltBlockObject, rebuiltBlockObject.Coordinates);
            int rebuiltDependents = structuralCollapse.RebuiltBlockObjectCount +
                RebuildPaths(target, overlappingPathInfrastructure);
            runtimeSettingsSnapshot.ApplyTo(rebuiltBlockObject);
            if (!rebuiltBlockObject.IsUnfinished)
            {
                throw new InvalidOperationException($"Native construction rebuild recreated {target.SpecId} outside unfinished state.");
            }

            _logSink.Info(
                "wildfire_timberborn_structure_burn_rebuilt_unfinished " +
                $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
                $"target={TimberbornLog.FormatToken(target.SpecId)} " +
                $"district_center={isDistrictCenter.ToString().ToLowerInvariant()} " +
                $"structural_collapse_rebuilt_dependents={structuralCollapse.RebuiltBlockObjectCount} " +
                $"structural_collapse_destroyed_terrain={structuralCollapse.DestroyedTerrainCount} " +
                $"recoverable_good_providers_disabled={disabledRecoverableGoodProviders} " +
                $"runtime_settings_restored={runtimeSettingsSnapshot.HasSettings.ToString().ToLowerInvariant()} " +
                $"cell={target.CellIndex}");
            return new(rebuiltBlockObject, site, rebuiltDependents);
        }
        catch (Exception exception) when (exception is not InvalidOperationException)
        {
            throw new InvalidOperationException("Native construction rebuild failed.", exception);
        }
    }

    private CollapsePlan PrepareCollapse(BlockObject compromisedBlockObject)
    {
        if (_terrainPhysicsService is null)
        {
            return new CollapsePlan(Array.Empty<Dependent>(), Array.Empty<Vector3Int>());
        }

        if (_entityService is null || _constructionFactory is null)
        {
            throw new InvalidOperationException("Native structural collapse requires Timberborn entity and construction services.");
        }

        HashSet<Vector3Int> terrainToDestroy = new();
        HashSet<BlockObject> blockObjectsToCollapse = new();
        _terrainPhysicsService.GetTerrainAndBlockObjectStack(
            new[] { compromisedBlockObject },
            terrainToDestroy,
            blockObjectsToCollapse);

        int compromisedObjectHash = RuntimeHelpers.GetHashCode(compromisedBlockObject);
        Dependent[] dependentSnapshots = blockObjectsToCollapse
            .Where(candidate => RuntimeHelpers.GetHashCode(candidate) != compromisedObjectHash)
            .GroupBy(static candidate => RuntimeHelpers.GetHashCode(candidate))
            .Select(static group => group.First())
            .Where(static candidate => candidate.IsFinished)
            .Select(CaptureDependent)
            .ToArray();
        Vector3Int[] terrain = terrainToDestroy
            .OrderByDescending(static coordinates => coordinates.z)
            .ThenBy(static coordinates => coordinates.x)
            .ThenBy(static coordinates => coordinates.y)
            .ToArray();

        if (terrain.Length > 0 && _terrainDestroyer is null)
        {
            throw new InvalidOperationException("Native structural collapse found terrain but TerrainDestroyer is unavailable.");
        }

        return new CollapsePlan(dependentSnapshots, terrain);
    }

    private CollapseResult ApplyCollapse(
        CollapsePlan plan,
        TimberbornStructureBurnDamageTarget target)
    {
        if (plan.Dependents.Length == 0 && plan.Terrain.Length == 0)
        {
            return CollapseResult.Empty;
        }

        // Delete from the top down, then restore supports first. Keep the same
        // tie break in both directions for dependents on a shared level.
        foreach (var entry in plan.Dependents.OrderByDescending(d => d.BaseZ).ThenBy(d => d.StableHash))
            _entityService!.Delete(entry.BlockObject);
        foreach (var coordinates in plan.Terrain)
            _terrainDestroyer!.DestroyTerrain(coordinates);
        foreach (var entry in plan.Dependents.OrderBy(d => d.BaseZ).ThenBy(d => d.StableHash))
            RecreateDependent(target, entry);

        _logSink.Info(
            "wildfire_timberborn_structure_native_structural_collapse_applied " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"target={TimberbornLog.FormatToken(target.SpecId)} " +
            $"deleted_dependents={plan.Dependents.Length} " +
            $"rebuilt_dependents_unfinished={plan.Dependents.Length} " +
            $"destroyed_terrain={plan.Terrain.Length} " +
            $"cell={target.CellIndex}");
        return new CollapseResult(plan.Dependents.Length, plan.Terrain.Length);
    }

    private static Dependent CaptureDependent(BlockObject blockObject)
    {
        if (!blockObject.TryGetComponent(out Building building) || building.Spec is null)
        {
            throw new InvalidOperationException($"Native structural collapse cannot resolve building spec for dependent {blockObject.Name}.");
        }

        return new Dependent(
            RuntimeHelpers.GetHashCode(blockObject),
            blockObject.Name,
            blockObject,
            TimberbornConstructionRebuild.Prepare(blockObject),
            blockObject.BaseZ,
            CaptureRuntimeSettings(blockObject));
    }

    private void RecreateDependent(
        TimberbornStructureBurnDamageTarget target,
        Dependent snapshot)
    {
        BlockObject rebuiltBlockObject = snapshot.Rebuild.CreateUnfinished(_constructionFactory!);
        snapshot.RuntimeSettings.ApplyTo(rebuiltBlockObject);
        if (!rebuiltBlockObject.IsUnfinished)
        {
            throw new InvalidOperationException($"Native structural collapse recreated {snapshot.SpecId} outside unfinished state.");
        }

        _logSink.Info(
            "wildfire_timberborn_structure_collapse_dependent_rebuilt_unfinished " +
            $"structure_stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"structure={TimberbornLog.FormatToken(target.SpecId)} " +
            $"dependent={TimberbornLog.FormatToken(snapshot.SpecId)} " +
            $"runtime_settings_restored={snapshot.RuntimeSettings.HasSettings.ToString().ToLowerInvariant()} " +
            $"cell={target.CellIndex}");
    }

    private IEnumerable<BlockObject> ResolveOverlappingPathInfrastructure(BlockObject structureBlockObject)
    {
        Vector3Int[] structureCoordinates = structureBlockObject.PositionedBlocks
            .GetOccupiedCoordinates()
            .ToArray();
        IEnumerable<Vector3Int> sameVolumeCoordinates = structureCoordinates;
        IEnumerable<Vector3Int> overheadFootprintCoordinates = ResolveOverheadFootprintCoordinates(structureCoordinates);
        return sameVolumeCoordinates
            .Concat(overheadFootprintCoordinates)
            .SelectMany(coordinates => _blockService.GetObjectsWithComponentAt<BlockObject>(coordinates))
            .Where(static candidate => IsPathInfrastructureName(candidate.Name))
            .Where(candidate => RuntimeHelpers.GetHashCode(candidate) != RuntimeHelpers.GetHashCode(structureBlockObject))
            .GroupBy(static candidate => RuntimeHelpers.GetHashCode(candidate))
            .Select(static group => group.First())
            .Where(static candidate => candidate.IsFinished);
    }

    private IEnumerable<Vector3Int> ResolveOverheadFootprintCoordinates(IReadOnlyList<Vector3Int> structureCoordinates)
    {
        if (structureCoordinates.Count == 0)
        {
            return Array.Empty<Vector3Int>();
        }

        int minZ = structureCoordinates.Min(static coordinates => coordinates.z);
        int maxZ = Math.Min(_grid.Depth - 1, structureCoordinates.Max(static coordinates => coordinates.z) + 8);
        return structureCoordinates
            .GroupBy(static coordinates => (coordinates.x, coordinates.y))
            .Select(static group => group.Key)
            .SelectMany(column => Enumerable
                .Range(minZ, maxZ - minZ + 1)
                .Select(z => new Vector3Int(column.x, column.y, z)));
    }

    private int RebuildPaths(
        TimberbornStructureBurnDamageTarget structureTarget,
        IReadOnlyList<OverlappingPathRebuild> pathInfrastructure)
    {
        if (pathInfrastructure.Count == 0)
        {
            return 0;
        }

        if (_entityService is null || _constructionFactory is null)
        {
            throw new InvalidOperationException("Overlapping path construction rollback requires Timberborn entity and construction services.");
        }

        int rebuilt = 0;
        foreach (var path in pathInfrastructure)
            if (TryRebuildPath(structureTarget, path)) rebuilt++;
        return rebuilt;
    }

    private bool TryRebuildPath(
        TimberbornStructureBurnDamageTarget structureTarget,
        OverlappingPathRebuild path)
    {
        BlockObject pathBlockObject = path.BlockObject;
        if (pathBlockObject.IsUnfinished)
        {
            return true;
        }

        if (!pathBlockObject.IsFinished)
        {
            return false;
        }

        string pathSpecId = pathBlockObject.Name;
        _entityService!.Delete(pathBlockObject);
        BlockObject rebuiltPathBlockObject = path.Rebuild.CreateUnfinished(_constructionFactory!);
        if (!rebuiltPathBlockObject.IsUnfinished)
        {
            throw new InvalidOperationException($"Overlapping path construction rollback recreated {pathSpecId} outside unfinished state.");
        }

        _logSink.Info(
            "wildfire_timberborn_structure_overlapping_path_rebuilt_unfinished " +
            $"structure_stable_id={TimberbornLog.FormatToken(structureTarget.StableId)} " +
            $"structure={TimberbornLog.FormatToken(structureTarget.SpecId)} " +
            $"path={TimberbornLog.FormatToken(pathSpecId)} " +
            $"cell={structureTarget.CellIndex}");
        return true;
    }

    private static object ResolveDistrictService(BlockObject blockObject)
    {
        object? districtCenter = blockObject.AllComponents
            .FirstOrDefault(static component =>
                component.GetType().FullName == "Timberborn.GameDistricts.DistrictCenter");
        if (districtCenter is null)
        {
            throw new InvalidOperationException($"Native construction rebuild cannot resolve DistrictCenter component for {blockObject.Name}.");
        }

        object? districtService = districtCenter.GetType()
            .GetField("_districtService", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(districtCenter);
        return districtService ?? throw new InvalidOperationException("Native construction rebuild cannot resolve DistrictService.");
    }

    private static object ResolveDistrictUpdater(object districtService)
    {
        object? districtUpdater = districtService.GetType()
            .GetField("_districtUpdater", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(districtService);
        return districtUpdater ?? throw new InvalidOperationException("Native construction rebuild cannot resolve DistrictUpdater.");
    }

    private static void FlushDistrictRemoval(object districtUpdater)
    {
        InvokeDistrictUpdaterFlush(districtUpdater, "ProcessRegularChanges");
        InvokeDistrictUpdaterFlush(districtUpdater, "ProcessInstantChanges");
    }

    private static void InvokeDistrictUpdaterFlush(object districtUpdater, string methodName)
    {
        MethodInfo? method = districtUpdater.GetType()
            .GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (method is null)
        {
            throw new InvalidOperationException($"Native construction rebuild cannot flush {methodName}.");
        }

        method.Invoke(districtUpdater, new object?[] { null });
    }

    internal ConstructionSite? TryGetConstructionSite(BlockObject blockObject, Vector3Int coordinates)
    {
        if (blockObject.TryGetComponent(out ConstructionSite directConstructionSite))
        {
            return directConstructionSite;
        }

        return _blockService
            .GetObjectsWithComponentAt<ConstructionSite>(coordinates)
            .OrderBy(static candidate => RuntimeHelpers.GetHashCode(candidate))
            .FirstOrDefault();
    }

    private static int DisableRecoverableGoodProviders(BlockObject blockObject)
    {
        object[] transformComponents = blockObject.Transform
            .GetComponentsInChildren<Component>(includeInactive: true)
            .Where(static component => component is not null)
            .Cast<object>()
            .ToArray();
        return blockObject.AllComponents
            .Cast<object>()
            .Concat(transformComponents)
            .GroupBy(static component => RuntimeHelpers.GetHashCode(component))
            .Select(static group => group.First())
            .Where(static component =>
                component.GetType().FullName == "Timberborn.RecoverableGoodSystem.RecoverableGoodProvider")
            .Select(static component => TryInvokeNoArgumentMethod(component, "DisableGoodRecovery") ? 1 : 0)
            .Sum();
    }

    private static RuntimeSettings CaptureRuntimeSettings(BlockObject blockObject)
    {
        var manufactory = blockObject.AllComponents.OfType<Manufactory>().SingleOrDefault();
        var manufactorySnapshot = manufactory is null ? null : TimberbornRebuildManufactorySnapshot.Capture(manufactory);
        TimberbornRebuildInventorySnapshot[] inventorySnapshots =
            TimberbornRebuildInventorySnapshot.CaptureAll(blockObject.AllComponents.OfType<Inventory>());
        return new RuntimeSettings(manufactorySnapshot, inventorySnapshots);
    }

    private static bool TryInvokeNoArgumentMethod(object target, string methodName)
    {
        try
        {
            MethodInfo? method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null,
                Type.EmptyTypes,
                modifiers: null);
            if (method is null)
            {
                return false;
            }

            method.Invoke(target, null);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private readonly record struct RuntimeSettings(
        TimberbornRebuildManufactorySnapshot? ManufactorySnapshot,
        TimberbornRebuildInventorySnapshot[] InventorySnapshots)
    {
        public bool HasSettings => ManufactorySnapshot is not null || InventorySnapshots.Length > 0;

        public void ApplyTo(BlockObject blockObject)
        {
            var manufactory = blockObject.AllComponents.OfType<Manufactory>().SingleOrDefault();
            if ((manufactory is null) != (ManufactorySnapshot is null))
                throw new InvalidOperationException("Rebuilt manufactory does not match the captured batch state.");
            if (manufactory is not null) ManufactorySnapshot!.ApplyTo(manufactory);
            TimberbornRebuildInventorySnapshot.ApplyAll(InventorySnapshots, blockObject);
        }
    }

    private readonly record struct CollapseResult(
        int RebuiltBlockObjectCount,
        int DestroyedTerrainCount)
    {
        public static readonly CollapseResult Empty = new(
            RebuiltBlockObjectCount: 0,
            DestroyedTerrainCount: 0);
    }

    private sealed record CollapsePlan(
        Dependent[] Dependents,
        Vector3Int[] Terrain);

    private sealed record OverlappingPathRebuild(BlockObject BlockObject, TimberbornConstructionRebuild Rebuild);

    private sealed record Dependent(
        int StableHash,
        string SpecId,
        BlockObject BlockObject,
        TimberbornConstructionRebuild Rebuild,
        int BaseZ,
        RuntimeSettings RuntimeSettings);

    internal static bool IsDistrictCenterName(string name)
    {
        return name.Contains("DistrictCenter", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPathInfrastructureName(string name)
    {
        return name.Contains("Path", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Platform", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Bridge", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Stair", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Overhang", StringComparison.OrdinalIgnoreCase);
    }
}
