using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.Cutting;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.Gathering;
using Timberborn.GoodStackSystem;
using Timberborn.RecoveredGoodSystem;
using Timberborn.InventorySystem;
using Timberborn.Stockpiles;
using Timberborn.Yielding;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;
using System.Diagnostics;

namespace Wildfire.Timberborn.Runtime;

/// <summary>
/// Capture-only input for the future owned initializer and saved-owner restore. No fire fields, tokens, body damage or native
/// effects are published. Call on the native thread at a settled load boundary without an async gap.
/// </summary>
public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly EntityRegistry _entities;
    private readonly TimberbornNativeFootprintCache _footprints = new();
    private readonly TimberbornInitialEnvironmentCaptureProvider _environment;
    private readonly INativeResourceMutationGuard _guard;
    internal string LastCaptureProfile { get; private set; } = "native_capture=unmeasured";
    public TimberbornInitialWorldProjectionProvider(EntityRegistry entities,
        TimberbornInitialEnvironmentCaptureProvider environment, INativeResourceMutationGuard guard)
    {
        _entities = entities ?? throw new ArgumentNullException(nameof(entities));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));
    }

    public TimberbornInitialWorldCapture Capture(FireGrid grid) => _guard.CaptureAtRest(() => CaptureDuringScope(grid));

    // Initial session composition owns the same guard through capture, backend staging and final reread.
    internal TimberbornInitialWorldCapture CaptureDuringScope(FireGrid grid) => CaptureWorldDuringScope(grid, Array.Empty<Guid>());

    private TimberbornInitialWorldCapture CaptureWorldDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds)
    {
        var read = ReadWorldDuringScope(grid, historicalIds);
        read.ValidateUnchanged();
        return read.World;
    }

    private NativeWorldRead ReadWorldDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds)
    {
        long started = Stopwatch.GetTimestamp();
        long startedBytes = GC.GetAllocatedBytesForCurrentThread();
        var environment = _environment.Capture(grid);
        long environmentAt = Stopwatch.GetTimestamp();
        long environmentBytes = GC.GetAllocatedBytesForCurrentThread();
        var entities = _entities.Entities.ToArray(); // Native property is a view of a mutable instantiation list.
        _footprints.RetainEntities(_entities.Entities.Select(entity => entity.EntityId));
        var bodies = new List<TimberbornInitialMaterialBody>();
        var excluded = new List<TimberbornInitialExcludedEntity>();
        var declarations = new List<TimberbornBodyInventoryDeclarations>();
        var waterSources = new List<TimberbornInitialWaterSource>();
        var validate = new List<Action>();
        foreach (var entity in entities)
        {
            if (!entity.TryGetComponent<BlockObject>(out var block))
            {
                validate.Add(() =>
                {
                    if (entity.TryGetComponent<BlockObject>(out _))
                        throw new InvalidOperationException("Native entity acquired a block during initial capture.");
                });
                continue;
            }
            var id = entity.EntityId;
            if (id == Guid.Empty) throw new InvalidOperationException("Native material has no settled Guid.");
            if (!ReferenceEquals(block.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native block references another entity.");
            var reason = Exclusion(entity, block);
            if (reason == TimberbornInitialCaptureExclusion.EnvironmentalWaterSource)
            {
                var waterPlacement = block.Placement;
                var waterBlocks = block.Blocks;
                var source = new TimberbornInitialWaterSource(id, block.Name, TimberbornEntityComponentCells.IsBadwaterSourceName(block.Name),
                    _footprints.Project(id, waterBlocks, waterPlacement, grid));
                waterSources.Add(source);
                validate.Add(() =>
                {
                    if (!ReferenceEquals(_entities.GetEntity(id), entity) || entity.EntityId != id || block.Name != source.SpecId ||
                        !entity.TryGetComponent<BlockObject>(out var currentBlock) || !ReferenceEquals(currentBlock, block) ||
                        Exclusion(entity, block) != TimberbornInitialCaptureExclusion.EnvironmentalWaterSource ||
                        !block.Placement.Equals(waterPlacement) || !ReferenceEquals(block.Blocks, waterBlocks))
                        throw new InvalidOperationException("Native water source changed during initial capture.");
                });
                continue;
            }
            if (reason is { } omission &&
                !(omission == TimberbornInitialCaptureExclusion.TreeLeftover &&
                  (historicalIds.Contains(id) || HasUnownedHarvestStock(entity, block, grid))))
            {
                var excludedName = block.Name;
                var classified = omission;
                if (omission == TimberbornInitialCaptureExclusion.TreeLeftover &&
                    CaptureEmptyRemnant(entity, block, grid, validate))
                    classified = TimberbornInitialCaptureExclusion.EmptyTreeRemnant;
                excluded.Add(new(id, excludedName, classified));
                validate.Add(() =>
                {
                    if (!ReferenceEquals(_entities.GetEntity(id), entity) || entity.EntityId != id ||
                        !entity.TryGetComponent<BlockObject>(out var currentBlock) || !ReferenceEquals(currentBlock, block) ||
                        block.Name != excludedName || Exclusion(entity, block) != omission)
                        throw new InvalidOperationException("Excluded native body eligibility changed during initial capture.");
                });
                continue;
            }
            var placement = block.Placement;
            var blocks = block.Blocks;
            var declared = TimberbornNativeInventoryRoles.Capture(entity);
            var body = CaptureBodyFacts(entity, block, grid, declared);
            if (reason == TimberbornInitialCaptureExclusion.TreeLeftover && !historicalIds.Contains(id) &&
                (!body.IsHarvestedTree || !body.Inventories.Any(inventory => inventory.Stock.Count != 0)))
                throw new InvalidOperationException("Unowned harvested stock changed during native admission.");
            bodies.Add(body);
            declarations.Add(new(id, declared.Select(inventory => inventory.Declaration)));
            validate.Add(() =>
            {
                if (!ReferenceEquals(_entities.GetEntity(id), entity) || entity.EntityId != id ||
                    !entity.TryGetComponent<BlockObject>(out var currentBlock) || !ReferenceEquals(currentBlock, block) ||
                    Exclusion(entity, block) != reason || !block.Placement.Equals(placement) || !ReferenceEquals(block.Blocks, blocks) ||
                    !SameBodyInventoryReadings(entity, block, grid, body, declared))
                    throw new InvalidOperationException("Native body changed during initial capture; no projection was published.");
            });
        }
        long bodiesAt = Stopwatch.GetTimestamp();
        long bodiesBytes = GC.GetAllocatedBytesForCurrentThread();
        var world = new TimberbornInitialWorldCapture(grid, bodies, excluded, waterSources, environment, new(declarations));
        return new(world, () =>
        {
            long verificationStarted = Stopwatch.GetTimestamp();
            long verificationStartedBytes = GC.GetAllocatedBytesForCurrentThread();
            _environment.RequireUnchanged(environment);
            long environmentVerifiedAt = Stopwatch.GetTimestamp();
            long environmentVerifiedBytes = GC.GetAllocatedBytesForCurrentThread();
            foreach (var check in validate) check();
            var current = _entities.Entities;
            if (current.Count != entities.Length || current.Where((entity, index) => !ReferenceEquals(entity, entities[index])).Any())
                throw new InvalidOperationException("Native entity membership changed during initial capture.");
            double ms = 1000d / Stopwatch.Frequency;
            LastCaptureProfile = FormattableString.Invariant($"native_environment_bytes={environmentBytes - startedBytes} native_bodies_bytes={bodiesBytes - environmentBytes} native_environment_verify_bytes={environmentVerifiedBytes - verificationStartedBytes} native_bodies_verify_bytes={GC.GetAllocatedBytesForCurrentThread() - environmentVerifiedBytes} native_environment_ms={(environmentAt - started) * ms:F3} native_bodies_ms={(bodiesAt - environmentAt) * ms:F3} native_environment_verify_ms={(environmentVerifiedAt - verificationStarted) * ms:F3} native_bodies_verify_ms={(Stopwatch.GetTimestamp() - environmentVerifiedAt) * ms:F3}");
        });
    }

    private sealed record NativeWorldRead(TimberbornInitialWorldCapture World, Action ValidateUnchanged);

    private bool CaptureEmptyRemnant(EntityComponent entity, BlockObject block, FireGrid grid, List<Action> validate)
    {
        var inventories = TimberbornNativeInventoryRoles.Capture(entity);
        var body = CaptureBodyFacts(entity, block, grid, inventories);
        if (ReadDeathState(entity, body.Shape) != true || !TimberbornHarvestedTreeEvidence.ObserveEmpty(entity, body))
            return false;
        var placement = block.Placement;
        var blocks = block.Blocks;
        validate.Add(() =>
        {
            if (!block.Placement.Equals(placement) || !ReferenceEquals(block.Blocks, blocks) ||
                !SameBodyInventoryReadings(entity, block, grid, body, inventories) ||
                ReadDeathState(entity, body.Shape) != true || !TimberbornHarvestedTreeEvidence.ObserveEmpty(entity, body))
                throw new InvalidOperationException("Empty native tree remnant changed during initial capture.");
        });
        return true;
    }

    private static bool SameInventories(IReadOnlyList<TimberbornDeclaredInventory> before, IReadOnlyList<TimberbornDeclaredInventory> after) =>
        before.Count == after.Count && before.Zip(after, (a, b) => a.Declaration == b.Declaration &&
            ReferenceEquals(a.Inventory, b.Inventory)).All(equal => equal);

    /// <summary>
    /// Called inside the owned restore session's existing CaptureAtRest guard; intentionally does not
    /// enter a nested guard. Reads required saved Guids, including disabled/leftover bodies. It does not
    /// admit fresh material, compare saved capacities, or replay initial-world eligibility filters.
    /// </summary>
    public IReadOnlyList<TimberbornInitialMaterialBody> CaptureRetainedBodies(FireGrid grid, IReadOnlyList<Guid> requiredIds)
    {
        if (requiredIds is null) throw new ArgumentNullException(nameof(requiredIds));
        var ids = requiredIds.OrderBy(id => id).ToArray();
        if (ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Retained capture requires unique nonempty native Guids.");
        _environment.RequireSettled(grid);
        _footprints.RetainEntities(_entities.Entities.Select(entity => entity.EntityId));
        var bodies = new List<TimberbornInitialMaterialBody>();
        var validate = new List<Action>();
        foreach (var id in ids)
        {
            var entity = RequireRetainedEntity(id);
            var block = RequireRetainedBlock(entity);
            var placement = block.Placement;
            var blocks = block.Blocks;
            bool finished = block.IsFinished;
            var declared = TimberbornNativeInventoryRoles.Capture(entity);
            var body = CaptureBodyFacts(entity, block, grid, declared);
            bodies.Add(body);
            validate.Add(() =>
            {
                if (!ReferenceEquals(RequireRetainedEntity(id), entity) || !ReferenceEquals(RequireRetainedBlock(entity), block) ||
                    !block.Placement.Equals(placement) || !ReferenceEquals(block.Blocks, blocks) || block.IsFinished != finished ||
                    !SameBodyInventoryReadings(entity, block, grid, body, declared))
                    throw new InvalidOperationException("Retained native body changed during restore capture.");
            });
        }
        foreach (var check in validate) check();
        _environment.RequireSettled(grid);
        return Array.AsReadOnly(bodies.ToArray());
    }

    private EntityComponent RequireRetainedEntity(Guid id)
    {
        var entity = _entities.GetEntity(id);
        if (entity is null || entity.EntityId != id || entity.Deleted || !entity.Initialized || !entity)
            throw new InvalidOperationException("Required saved native body is missing, deleted or not settled.");
        return entity;
    }

    private static BlockObject RequireRetainedBlock(EntityComponent entity)
    {
        if (!entity.TryGetComponent<BlockObject>(out var block) || !ReferenceEquals(block.GetComponent<EntityComponent>(), entity) ||
            block.IsPreview || !block.Positioned)
            throw new InvalidOperationException("Required saved body lacks its exact positioned native block.");
        return block;
    }

    private TimberbornInitialMaterialBody CaptureBodyFacts(EntityComponent entity, BlockObject block, FireGrid grid,
        IReadOnlyList<TimberbornDeclaredInventory> declared)
    {
        var body = new TimberbornInitialMaterialBody(entity.EntityId, block.Name, Shape(entity, block.Name), _footprints.Project(entity.EntityId, block.Blocks, block.Placement, grid),
            CaptureYields(entity), CaptureInventories(declared), CaptureConstruction(entity));
        if (!TimberbornHarvestedTreeEvidence.ObserveHarvest(entity, body) || ReadDeathState(entity, body.Shape) != true) return body;
        return new(body.EntityId, body.SpecId, body.Shape, body.Footprint, body.Yields, body.Inventories, body.ConstructionResources, isHarvestedTree: true);
    }

    private bool HasUnownedHarvestStock(EntityComponent entity, BlockObject block, FireGrid grid)
    {
        var body = CaptureBodyFacts(entity, block, grid, TimberbornNativeInventoryRoles.Capture(entity));
        return body.IsHarvestedTree && body.Inventories.Any(inventory => inventory.Stock.Count != 0);
    }

    private static IReadOnlyList<TimberbornBurnDamageResourceStack>? CaptureConstruction(EntityComponent entity)
    {
        if (!entity.TryGetComponent<Building>(out var building)) return null;
        if (!ReferenceEquals(building.GetComponent<EntityComponent>(), entity))
            throw new InvalidOperationException("Construction definition belongs to another native entity.");
        return TimberbornConstructionMaterials.Read(building.Spec);
    }



    private static TimberbornInitialCaptureExclusion? Exclusion(EntityComponent entity, BlockObject block)
    {
        if (entity.Deleted || !entity) return TimberbornInitialCaptureExclusion.Deleted;
        if (!entity.Initialized) return TimberbornInitialCaptureExclusion.Uninitialized;
        if (block.IsPreview) return TimberbornInitialCaptureExclusion.Preview;
        if (!block.Positioned) return TimberbornInitialCaptureExclusion.Unpositioned;
        if (!block.IsFinished) return HasPendingConstruction(entity)
            ? TimberbornInitialCaptureExclusion.PendingConstruction : TimberbornInitialCaptureExclusion.Unfinished;
        if (TimberbornEntityComponentCells.IsWaterSourceName(block.Name) || TimberbornEntityComponentCells.IsBadwaterSourceName(block.Name))
            return TimberbornInitialCaptureExclusion.EnvironmentalWaterSource;
        if (TimberbornEntityComponentCells.IsTreeName(block.Name) && !TimberbornEntityComponentCells.IsTreeFuelSource(block))
            return TimberbornInitialCaptureExclusion.TreeLeftover;
        return null;
    }

    private static bool HasPendingConstruction(EntityComponent entity)
    {
        if (!entity.TryGetComponent<ConstructionSite>(out var site)) return false;
        if (!ReferenceEquals(site.GetComponent<EntityComponent>(), entity))
            throw new InvalidOperationException("Native construction site belongs to another body.");
        return true;
    }

    private static TimberbornInitialBodyShape Shape(EntityComponent entity, string name)
    {
        if (entity.TryGetComponent<Stockpile>(out _)) return TimberbornInitialBodyShape.Stockpile;
        // Physical construction determines the body; a name may describe its function.
        if (entity.TryGetComponent<Building>(out _)) return TimberbornInitialBodyShape.Structure;
        if (TimberbornEntityComponentCells.IsInfrastructureName(name)) return TimberbornInitialBodyShape.Infrastructure;
        if (entity.TryGetComponent<TreeComponent>(out _) || TimberbornEntityComponentCells.IsTreeName(name)) return TimberbornInitialBodyShape.Tree;
        var profile = TimberbornBurnableCatalog.Default.Lookup(name);
        if (profile.Known && profile.Type == "crop") return TimberbornInitialBodyShape.Crop;
        if (profile.Known && profile.Type == "bush") return TimberbornInitialBodyShape.Vegetation;
        if (entity.TryGetComponent<RecoveredGoodStack>(out _)) return TimberbornInitialBodyShape.RecoveredGoodStack;
        if (entity.TryGetComponent<GoodStack>(out _)) return TimberbornInitialBodyShape.GoodStack;
        return TimberbornInitialBodyShape.Unknown;
    }

    private static IReadOnlyList<TimberbornNamedYieldMaterial> CaptureYields(EntityComponent entity)
    {
        entity.TryGetComponent<Cuttable>(out var cuttable);
        entity.TryGetComponent<Gatherable>(out var gatherable);
        var named = entity.GetComponentsAllocating<Yielder>();
        if (cuttable is not null && !named.Any(yielder => ReferenceEquals(yielder, cuttable.Yielder)) ||
            gatherable is not null && !named.Any(yielder => ReferenceEquals(yielder, gatherable.Yielder)))
            throw new InvalidOperationException("Native yield role points outside its body's named yielders.");
        return named.Select(yielder =>
        {
            if (!ReferenceEquals(yielder.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Named yield references another native body.");
            var role = ReferenceEquals(cuttable?.Yielder, yielder) ? TimberbornCapturedYieldRole.Cuttable :
                ReferenceEquals(gatherable?.Yielder, yielder) ? TimberbornCapturedYieldRole.Gatherable : TimberbornCapturedYieldRole.Unclassified;
            return CaptureNamedYield(yielder, role, role == TimberbornCapturedYieldRole.Cuttable && cuttable!.RemoveOnCut);
        }).ToArray();
    }

    private static TimberbornNamedYieldMaterial CaptureNamedYield(Yielder yielder, TimberbornCapturedYieldRole role, bool removeOnCut)
    {
        var spec = yielder.YielderSpec ?? throw new InvalidOperationException("Native yielder has no settled definition.");
        if (spec.Yield is null || spec.YielderComponentName != yielder.ComponentName)
            throw new InvalidOperationException("Native yielder name does not match its configured definition.");
        var actual = yielder.Yield;
        return new(role, yielder.ComponentName, actual.GoodId, actual.Amount, spec.Yield.Id, spec.Yield.Amount, removeOnCut, yielder.Enabled);
    }

    // Complete topology has already been validated. Native references live only through this observation.
    private static IReadOnlyList<TimberbornInventoryMaterial> CaptureInventories(IReadOnlyList<TimberbornDeclaredInventory> declared) =>
        declared.Select(binding => CaptureInventoryMaterial(binding.Declaration, binding.Inventory))
            .Where(material => material is not null).Cast<TimberbornInventoryMaterial>().ToArray();

    private bool SameBodyInventoryReadings(EntityComponent entity, BlockObject block, FireGrid grid,
        TimberbornInitialMaterialBody before, IReadOnlyList<TimberbornDeclaredInventory> declared)
    {
        var current = TimberbornNativeInventoryRoles.Capture(entity);
        if (!SameInventories(declared, current)) return false;
        // Compare the actual facts to the already validated immutable body. Rebuilding a
        // second body also recompiles profiles, gaps and canonical collections needlessly.
        if (entity.EntityId != before.EntityId || block.Name != before.SpecId || Shape(entity, block.Name) != before.Shape ||
            !before.Footprint.SequenceEqual(_footprints.Project(entity.EntityId, block.Blocks, block.Placement, grid)) ||
            !before.Yields.SequenceEqual(CaptureYields(entity).OrderBy(yield => yield.ComponentName, StringComparer.Ordinal))) return false;
        var construction = CaptureConstruction(entity);
        if (before.ConstructionResources is null ? construction is not null :
            construction is null || !before.ConstructionResources.SequenceEqual(construction)) return false;
        var inventories = CaptureInventories(current);
        if (before.Inventories.Count != inventories.Count) return false;
        for (int index = 0; index < inventories.Count; index++)
        {
            var saved = before.Inventories[index]; var observed = inventories[index];
            if (saved.Declaration != observed.Declaration || saved.Enabled != observed.Enabled ||
                !saved.Stock.SequenceEqual(observed.Stock)) return false;
        }
        bool harvested = TimberbornHarvestedTreeEvidence.ObserveHarvest(entity, before) && ReadDeathState(entity, before.Shape) == true;
        return before.IsHarvestedTree == harvested && SameInventories(current, TimberbornNativeInventoryRoles.Capture(entity));
    }

    // A harvestable's dormant empty GoodStack remains a declaration without a physical material part.
    private static TimberbornInventoryMaterial? CaptureInventoryMaterial(TimberbornInventoryDeclaration declaration, Inventory inventory)
    {
        var material = new TimberbornInventoryMaterial(declaration, inventory.Enabled,
            inventory.Stock.Select(good => new TimberbornStoredGoodStack(good.GoodId, good.Amount)));
        return declaration.Role == TimberbornNativeInventoryRole.GoodStack && !material.Enabled && material.Stock.Count == 0 ? null : material;
    }
}
