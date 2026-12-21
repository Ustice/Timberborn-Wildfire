using Bindito.Core;
using Timberborn.Automation;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.DwellingSystem;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.RecoverableGoodSystem;
using Timberborn.Stockpiles;
using Timberborn.TerrainPhysics;
using Timberborn.TemplateSystem;
using Timberborn.UnderstructureSystem;
using Timberborn.Workshops;
using UnityEngine;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Full-cost rebuild of supported buildings without structural dependents or material salvage.</summary>
public sealed class TimberbornOwnedStructureRebuildApi : ITimberbornOwnedStructureRebuildApi
{
    private readonly IContainer _container;
    private readonly IBlockService _blocks;
    private readonly EntityRegistry _entities;
    private readonly EntityService _service;
    private readonly ConstructionFactory _construction;
    private readonly ITerrainPhysicsService _physics;

    public TimberbornOwnedStructureRebuildApi(EntityRegistry entities, EntityService service,
        ConstructionFactory construction, ITerrainPhysicsService physics, IContainer container, IBlockService blocks)
    { _entities = entities; _service = service; _construction = construction; _physics = physics; _container = container; _blocks = blocks; }

    private enum Family { Unsupported, HaulingPost, Storage, Housing, Platform, Shaft, Workshop, Geothermal }

    private static Family Classify(string template) => template switch
    {
        "Bakery.Folktails" or "Grill.Folktails" or "Herbalist.Folktails" => Family.Workshop,
        "GeothermalEngine.Folktails" or "GeothermalEngine.IronTeeth" => Family.Geothermal,
        _ when IsPoweredWorkshop(template) => Family.Workshop,
        "HaulingPost.Folktails" or "HaulingPost.IronTeeth" => Family.HaulingPost,
        "SmallWarehouse.Folktails" or "MediumWarehouse.Folktails" or "LargeWarehouse.Folktails" or
        "SmallWarehouse.IronTeeth" or "MediumWarehouse.IronTeeth" or "LargeWarehouse.IronTeeth" or
        "SmallPile.Folktails" or "LargePile.Folktails" or
        "SmallIndustrialPile.IronTeeth" or "LargeIndustrialPile.IronTeeth" => Family.Storage,
        "MiniLodge.Folktails" or "Lodge.Folktails" or "DoubleLodge.Folktails" or "TripleLodge.Folktails" or
        "Barrack.IronTeeth" or "LargeBarrack.IronTeeth" or "Rowhouse.IronTeeth" or "LargeRowhouse.IronTeeth"
            => Family.Housing,
        "Platform.Folktails" or "Platform.IronTeeth" => Family.Platform,
        "PowerShaft.Folktails" or "PowerShaft.IronTeeth" or
        "VerticalPowerShaft.Folktails" or "VerticalPowerShaft.IronTeeth" => Family.Shaft,
        _ when TankContents.IsTank(template) => Family.Storage,
        _ => Family.Unsupported,
    };

    internal static bool IsPoweredWorkshop(string template) => template is
        "Smelter.Folktails" or "Smelter.IronTeeth" or
        "LumberMill.Folktails" or "IndustrialLumberMill.IronTeeth" or
        "GearWorkshop.Folktails" or "GearWorkshop.IronTeeth" or
        "WoodWorkshop.Folktails" or "WoodWorkshop.IronTeeth" or
        "PaperMill.Folktails" or "PrintingPress.Folktails" or "GreaseFactory.IronTeeth";

    internal static bool Supports(string template) => Classify(template) != Family.Unsupported;
    internal static bool IsStorage(string template) => Classify(template) == Family.Storage;
    internal static bool IsWorkshop(string template) => Classify(template) == Family.Workshop;
    internal static bool IsHousing(string template) => Classify(template) == Family.Housing;
    internal static bool IsSinglePlatform(string template) => Classify(template) == Family.Platform;
    internal static bool IsPowerShaft(string template) => Classify(template) == Family.Shaft;
    internal static bool IsGeothermal(string template) => Classify(template) == Family.Geothermal;

    public Func<Guid> Prepare(TimberbornOwnedStructureRebuildRequest request)
    {
        var entity = Resolve(request.EntityId);
        var block = entity.GetComponent<BlockObject>();
        var building = entity.GetComponent<Building>();
        if (request.Profile.SpecId != block.Name || !TimberbornConstructionMaterials.Read(building.Spec)
                .SequenceEqual(request.Profile.ConstructionResources) || request.Profile.ConstructionResources.Count == 0)
            throw new InvalidOperationException("Native rebuild cost differs from the retained original construction definition.");
        var goods = RequireStandalone(block);
        var rebuild = TimberbornConstructionRebuild.Prepare(block);
        var placement = block.Placement;
        var restoreSettings = CaptureSettings(block);
        var recovery = block.AllComponents.OfType<RecoverableGoodProvider>().ToArray();
        if (recovery.Length == 0) throw new InvalidOperationException("Native construction recovery provider is missing.");
        var salvage = goods is { IsEmpty: false }
            ? new NativeRecoveryPile(_container, _blocks).PrepareSalvage(block, goods) : null;
        bool attempted = false;
        return () =>
        {
            if (attempted) throw new InvalidOperationException("A native rebuild request cannot be replayed.");
            attempted = true;
            if (!ReferenceEquals(entity, Resolve(request.EntityId)) || !Equals(placement, block.Placement))
                throw new InvalidOperationException("Native rebuild owner or placement changed after preparation.");
            if (!ReferenceEquals(RequireStandalone(block), goods) || (salvage is null && goods is { IsEmpty: false }))
                throw new InvalidOperationException("Storage changed after preparation.");
            salvage?.Invoke();
            foreach (var provider in recovery) provider.DisableGoodRecovery();
            _service.Delete(block);
            var replacement = rebuild.CreateUnfinished(_construction);
            var site = replacement.GetComponent<ConstructionSite>();
            if (!site.Inventory.IsEmpty || replacement.AllComponents.OfType<Inventory>().Any(inventory => !inventory.IsEmpty))
                throw new InvalidOperationException("New full-cost reconstruction unexpectedly contains materials.");
            restoreSettings(replacement);
            return replacement.GetComponent<EntityComponent>().EntityId;
        };
    }

    private static Action<BlockObject> CaptureSettings(BlockObject source) => Classify(source.GetComponent<TemplateSpec>().TemplateName) switch
    {
        Family.Workshop => TimberbornRebuildWorkshopSettings.Capture(source).ApplyTo,
        Family.HaulingPost => TimberbornRebuildWorkplaceSettings.Capture(source).ApplyTo,
        Family.Storage => TimberbornRebuildStorageSettings.Capture(source).ApplyTo,
        Family.Housing => CapturePause(source),
        Family.Geothermal => source.GetComponent<PausableBuilding>() ? CapturePause(source) : static _ => { },
        // The captured blueprint and placement carry the orientation. Native neighbors reconnect on completion.
        Family.Platform or Family.Shaft => static _ => { },
        _ => throw new TimberbornStructureRebuildRefusal("Unsupported", "Owned full-cost reconstruction does not yet support this building's state."),
    };

    private static Action<BlockObject> CapturePause(BlockObject source)
    {
        var paused = source.GetComponent<PausableBuilding>().Paused;
        return target =>
        {
            var pause = target.GetComponent<PausableBuilding>();
            if (paused) pause.Pause(); else pause.Resume();
            if (pause.Paused != paused)
                throw new InvalidOperationException("Replacement building rejected the player's pause preference.");
        };
    }

    private EntityComponent Resolve(Guid id)
    {
        var entity = _entities.GetEntity(id);
        if (entity is null || !entity || entity.Deleted || !entity.Initialized || entity.EntityId != id)
            throw new InvalidOperationException("Original native reconstruction owner is unavailable.");
        return entity;
    }

    private Inventory? RequireStandalone(BlockObject block)
    {
        Inventory? goods = null;
        var family = Classify(block.GetComponent<TemplateSpec>().TemplateName);
        if (HasWiring(block.GetComponent<Automator>()))
            throw new TimberbornStructureRebuildRefusal("Wired", "Rebuilding would disconnect a live automation link.");
        if (family == Family.Geothermal) RequireField(block);
        if (family is Family.Workshop or Family.Storage)
        {
            var entrance = block.GetComponent<Enterable>();
            goods = family == Family.Workshop
                ? block.GetComponent<Manufactory>()?.Inventory
                : block.GetComponent<Stockpile>()?.Inventory;
            var reason = family == Family.Workshop ? WorkshopBlocker(goods, entrance) : StorageBlocker(goods, entrance);
            if (reason is not null)
                throw new TimberbornStructureRebuildRefusal(reason, "Building cannot be replaced while in use.");
        }
        if (family == Family.Housing)
        {
            if (!block.TryGetComponent(out Dwelling dwelling) || !block.TryGetComponent(out Enterable entrance) ||
                !block.TryGetComponent(out PausableBuilding _))
                throw new TimberbornStructureRebuildRefusal("Unsupported", "Incomplete native housing components.");
            RequireVacant(dwelling, entrance);
        }
        var construction = block.GetComponent<ConstructionSite>();
        if (!block.IsFinished || construction is null || block.AllComponents.OfType<Inventory>()
                .Any(inventory => !ReferenceEquals(inventory, construction.Inventory) && !ReferenceEquals(inventory, goods) && !inventory.IsEmpty))
            throw new TimberbornStructureRebuildRefusal("StoredGoods", "Full-cost reconstruction requires a finished building with no unhandled inventory.");
        // Finished sites retain their already-paid construction backing. This is body material,
        // not withdrawable stock or salvage. Native deletion discards it with recovery disabled.
        var backing = construction.Inventory.Stock.Select(item => new TimberbornBurnDamageResourceStack(item.GoodId, item.Amount))
            .OrderBy(item => item.ResourceId, StringComparer.Ordinal).ToArray();
        RequireDiscardableBacking(backing, TimberbornConstructionMaterials.Read(block.GetComponent<Building>().Spec));
        if (SupportsOthers(block, out _))
            throw new TimberbornStructureRebuildRefusal("Dependents", "Owned reconstruction of structural dependents requires separate accounting.");
        return goods;
    }

    // The panel can name an example. The safety decision never depends on localization.
    internal bool SupportsOthers(BlockObject block, out BlockObject? example)
    {
        var terrain = new HashSet<Vector3Int>(); var supported = new HashSet<BlockObject>();
        _physics.GetTerrainAndBlockObjectStack(new[] { block }, terrain, supported);
        supported.Remove(block);
        example = supported.FirstOrDefault();
        return terrain.Count != 0 || supported.Count != 0;
    }

    // Deleting an Automator removes both incoming and outgoing connections.
    // An input slot can exist even when the player has never connected it.
    internal static bool HasWiring(Automator? automator)
    {
        if (automator is null) return false;
        if (automator.Usages > 0) return true;
        foreach (var input in automator.InputConnections)
            if (input.IsConnected) return true;
        return false;
    }

    // Native initialization can bind a field when just one tile overlaps.
    // For a new site every foundation tile must still have that same field.
    private static void RequireField(BlockObject engine)
    {
        var field = engine.GetComponent<UnderstructureConstraint>()?.UnderstructureEntity;
        if (field is not null && field && !field.Deleted && field.Initialized &&
            field.GetComponent<TemplateSpec>().TemplateName == "GeothermalField" &&
            field.GetComponent<BlockObject>() is { IsFinished: true, Positioned: true } support)
        {
            var tiles = support.PositionedBlocks.GetFoundationBlocks().Select(b => b.Coordinates).ToHashSet();
            if (tiles.Count == 9 && tiles.SetEquals(engine.PositionedBlocks.GetFoundationBlocks().Select(b => b.Coordinates)))
                return;
        }
        throw new TimberbornStructureRebuildRefusal("Field", "Engine requires one complete geothermal field.");
    }

    internal static string? WorkshopBlocker(Inventory? stock, Enterable? entrance) =>
        entrance is null ? "Unsupported" : InventoryBlocker(stock, entrance);

    internal static string? StorageBlocker(Inventory? stock, Enterable? entrance) =>
        InventoryBlocker(stock, entrance);

    // An empty building can still own the destination of a hauler's trip.
    // Do not retire its native identity until both goods and claims are gone.
    private static string? InventoryBlocker(Inventory? stock, Enterable? entrance)
    {
        if (stock is null) return "Unsupported";
        foreach (var item in stock.Stock)
            if (!stock.HasUnreservedStock(item)) return "Outgoing";
        if (stock.ReservedCapacity().Count > 0) return "Incoming";
        if (entrance is { NumberOfEnterersInside: > 0 }) return "Inside";
        return null;
    }

    // Fire closure usually releases assignments first. A beaver can still
    // be physically inside, so recheck both facts before disabling recovery.
    internal static bool Vacant(Dwelling dwelling, Enterable entrance) =>
        dwelling.IsEmpty && entrance.NumberOfEnterersInside == 0;

    internal static void RequireVacant(Dwelling dwelling, Enterable entrance)
    {
        if (!Vacant(dwelling, entrance))
            throw new TimberbornStructureRebuildRefusal("Occupied", "Housing still has residents or occupants.");
    }

    internal static void RequireDiscardableBacking(IReadOnlyList<TimberbornBurnDamageResourceStack> backing,
        IReadOnlyList<TimberbornBurnDamageResourceStack> cost)
    {
        // Imported finished bodies can have empty native backing. Neither empty nor fully paid
        // backing is transferred or refunded: the replacement must pay its entire cost again.
        if (backing.Count != 0 && !backing.SequenceEqual(cost))
            throw new TimberbornStructureRebuildRefusal("Backing", "Original construction backing is neither empty nor the exact native cost.");
    }
}

internal sealed class TimberbornStructureRebuildRefusal : NotSupportedException
{
    internal string LocalizationKey { get; }
    internal TimberbornStructureRebuildRefusal(string reason, string message) : base(message)
        => LocalizationKey = "Wildfire.Recovery." + reason;
}
