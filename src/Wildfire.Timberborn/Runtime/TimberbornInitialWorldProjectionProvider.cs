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

namespace Wildfire.Timberborn.Runtime;

/// <summary>
/// Capture-only input for the future owned initializer and saved-owner restore. No fire fields, tokens, body damage or native
/// effects are published. Call on the native thread at a settled load boundary without an async gap.
/// </summary>
public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly EntityRegistry _entities;
    private readonly TimberbornPlantEvidence _plants = new();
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
        var read = ReadWorldDuringScope(grid, historicalIds, observeLifecycle: false);
        read.ValidateUnchanged();
        return read.World;
    }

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
            bool finished = block.IsFinished;
            var captured = CaptureBodyFacts(entity, block, grid);
            var body = captured.Body;
            bodies.Add(body);
            validate.Add(() =>
            {
                if (!ReferenceEquals(RequireRetainedEntity(id), entity) || !ReferenceEquals(RequireRetainedBlock(entity), block) ||
                    block.IsFinished != finished || !MatchesBody(entity, block, captured))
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

    private TimberbornInitialMaterialBody BuildBodyFacts(EntityComponent entity, string specId,
        IReadOnlyList<TimberbornMaterialFootprintSlot> footprint,
        IReadOnlyList<TimberbornDeclaredInventory> declared)
    {
        var shape = Shape(entity, specId);
        var body = new TimberbornInitialMaterialBody(entity.EntityId, specId, shape, footprint,
            CaptureYields(entity), CaptureInventories(declared), CaptureConstruction(entity), isHarvestedTree: false,
            treeGrowth: shape == TimberbornInitialBodyShape.Tree ? ReadInitialGrowth(entity, shape) : null);
        if (!_plants.ObserveHarvest(entity, body) || ReadDeathState(entity, body.Shape) != true) return body;
        return new(body.EntityId, body.SpecId, body.Shape, body.Footprint, body.Yields, body.Inventories, body.ConstructionResources, isHarvestedTree: true);
    }

    private bool HasUnownedHarvestStock(EntityComponent entity, BlockObject block, FireGrid grid)
    {
        var body = CaptureBodyFacts(entity, block, grid).Body;
        return body.IsHarvestedTree && body.Inventories.Any(inventory => inventory.Stock.Count != 0);
    }

    private static IReadOnlyList<TimberbornBurnDamageResourceStack>? CaptureConstruction(EntityComponent entity)
    {
        if (!entity.TryGetComponent<Building>(out var building)) return null;
        if (!ReferenceEquals(building.GetComponent<EntityComponent>(), entity))
            throw new InvalidOperationException("Construction definition belongs to another native entity.");
        return TimberbornConstructionMaterials.Read(building.Spec);
    }



    private static bool MatchesConstruction(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (!entity.TryGetComponent<Building>(out var building)) return body.ConstructionResources is null;
        if (!ReferenceEquals(building.GetComponent<EntityComponent>(), entity))
            throw new InvalidOperationException("Construction definition belongs to another native entity.");
        return body.ConstructionResources is { } costs && TimberbornConstructionMaterials.Matches(building.Spec, costs);
    }

    private static TimberbornInitialCaptureExclusion? Exclusion(EntityComponent entity, BlockObject block) =>
        Exclusion(entity, block, out _);

    private static TimberbornInitialCaptureExclusion? Exclusion(EntityComponent entity, BlockObject block,
        out string? specId, string? confirmedName = null)
    {
        specId = null;
        if (entity.Deleted || !entity) return TimberbornInitialCaptureExclusion.Deleted;
        if (!entity.Initialized) return TimberbornInitialCaptureExclusion.Uninitialized;
        if (block.IsPreview) return TimberbornInitialCaptureExclusion.Preview;
        if (!block.Positioned) return TimberbornInitialCaptureExclusion.Unpositioned;
        if (!block.IsFinished) return HasPendingConstruction(entity)
            ? TimberbornInitialCaptureExclusion.PendingConstruction : TimberbornInitialCaptureExclusion.Unfinished;
        specId = confirmedName ?? block.Name;
#if WILDFIRE_VERIFY_PROJECTION
        if (confirmedName is not null && confirmedName != block.Name)
            throw new InvalidOperationException("Native template differs from current Unity instance name.");
#endif
        var name = TimberbornMaterialName.Read(specId);
        if (name.WaterSource)
            return TimberbornInitialCaptureExclusion.EnvironmentalWaterSource;
        if (name.Tree && TimberbornEntityComponentCells.HasActiveLeftoverModel(block))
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
        var facts = TimberbornMaterialName.Read(name);
        if (facts.Infrastructure) return TimberbornInitialBodyShape.Infrastructure;
        if (entity.TryGetComponent<TreeComponent>(out _) || facts.Tree) return TimberbornInitialBodyShape.Tree;
        if (facts.NaturalShape != TimberbornInitialBodyShape.Unknown) return facts.NaturalShape;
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

    private bool SameBodyInventoryReadings(EntityComponent entity,
        TimberbornInitialMaterialBody before, IReadOnlyList<TimberbornDeclaredInventory> declared)
    {
        // Check references before reading stock. With no declared bindings there is
        // nothing to dereference. The final check still discovers new or invalid roles.
        if (declared.Count != 0 && !TimberbornNativeInventoryRoles.Matches(entity, declared, _inventories)) return false;
        // Compare the actual facts to the already validated immutable body. Rebuilding a
        // second body also recompiles profiles, gaps and canonical collections needlessly.
        if (Shape(entity, before.SpecId) != before.Shape ||
            !SameYieldReadings(entity, before.Yields)) return false;
#if WILDFIRE_VERIFY_PROJECTION
        var construction = CaptureConstruction(entity);
        if (before.ConstructionResources is null ? construction is not null :
            construction is null || !before.ConstructionResources.SequenceEqual(construction)) return false;
#else
        if (!MatchesConstruction(entity, before)) return false;
#endif
        if (!SameInventoryMaterialReadings(before.Inventories, declared)) return false;
        bool harvested = _plants.ObserveHarvest(entity, before) && ReadDeathState(entity, before.Shape) == true;
        return before.IsHarvestedTree == harvested && TimberbornNativeInventoryRoles.Matches(entity, declared, _inventories);
    }

    // A harvestable's dormant empty GoodStack remains a declaration without a physical material part.
    private static TimberbornInventoryMaterial? CaptureInventoryMaterial(TimberbornInventoryDeclaration declaration, Inventory inventory)
    {
        var material = new TimberbornInventoryMaterial(declaration, inventory.Enabled,
            inventory.Stock.Select(good => new TimberbornStoredGoodStack(good.GoodId, good.Amount)));
        return declaration.Role == TimberbornNativeInventoryRole.GoodStack && !material.Enabled && material.Stock.Count == 0 ? null : material;
    }
}
