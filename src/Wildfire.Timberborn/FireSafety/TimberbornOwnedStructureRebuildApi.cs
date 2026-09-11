using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.RecoverableGoodSystem;
using Timberborn.TerrainPhysics;
using Timberborn.WorkSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>First paid-rebuild slice: empty Hauling Posts without structural dependents or material salvage.</summary>
internal sealed class TimberbornOwnedStructureRebuildApi : ITimberbornOwnedStructureRebuildApi
{
    private readonly EntityRegistry _entities;
    private readonly EntityService _service;
    private readonly ConstructionFactory _construction;
    private readonly ITerrainPhysicsService _physics;

    internal TimberbornOwnedStructureRebuildApi(EntityRegistry entities, EntityService service,
        ConstructionFactory construction, ITerrainPhysicsService physics)
    { _entities = entities; _service = service; _construction = construction; _physics = physics; }

    public Func<Guid> Prepare(TimberbornOwnedStructureRebuildRequest request)
    {
        var entity = Resolve(request.EntityId);
        var block = entity.GetComponent<BlockObject>();
        var building = entity.GetComponent<Building>();
        if (block.Name is not ("HaulingPost.Folktails(Clone)" or "HaulingPost.IronTeeth(Clone)" or
            "HaulingPost.Folktails" or "HaulingPost.IronTeeth"))
            throw new NotSupportedException("Owned paid rebuild currently supports Hauling Posts only.");
        if (request.Profile.SpecId != block.Name || !TimberbornConstructionMaterials.Read(building.Spec)
                .SequenceEqual(request.Profile.ConstructionResources) || request.Profile.ConstructionResources.Count == 0)
            throw new InvalidOperationException("Native rebuild cost differs from the retained original construction definition.");
        RequireEmptyStandalone(block);
        var rebuild = TimberbornConstructionRebuild.Prepare(block);
        var placement = block.Placement;
        var workers = entity.GetComponent<Workplace>().DesiredWorkers;
        bool paused = entity.GetComponent<PausableBuilding>().Paused;
        var recovery = block.AllComponents.OfType<RecoverableGoodProvider>().ToArray();
        if (recovery.Length == 0) throw new InvalidOperationException("Native construction recovery provider is missing.");
        bool attempted = false;
        return () =>
        {
            if (attempted) throw new InvalidOperationException("A native rebuild request cannot be replayed.");
            attempted = true;
            if (!ReferenceEquals(entity, Resolve(request.EntityId)) || !Equals(placement, block.Placement))
                throw new InvalidOperationException("Native rebuild owner or placement changed after preparation.");
            RequireEmptyStandalone(block);
            foreach (var provider in recovery) provider.DisableGoodRecovery();
            _service.Delete(block);
            var replacement = rebuild.CreateUnfinished(_construction);
            var site = replacement.GetComponent<ConstructionSite>();
            if (!site.Inventory.IsEmpty || replacement.AllComponents.OfType<Inventory>().Any(inventory => !inventory.IsEmpty))
                throw new InvalidOperationException("New full-cost reconstruction unexpectedly contains materials.");
            var workplace = replacement.GetComponent<Workplace>();
            while (workplace.DesiredWorkers < workers) workplace.IncreaseDesiredWorkers();
            while (workplace.DesiredWorkers > workers) workplace.DecreaseDesiredWorkers();
            if (paused) replacement.GetComponent<PausableBuilding>().Pause();
            return replacement.GetComponent<EntityComponent>().EntityId;
        };
    }

    private EntityComponent Resolve(Guid id)
    {
        var entity = _entities.GetEntity(id);
        if (entity is null || !entity || entity.Deleted || !entity.Initialized || entity.EntityId != id)
            throw new InvalidOperationException("Original native reconstruction owner is unavailable.");
        return entity;
    }

    private void RequireEmptyStandalone(BlockObject block)
    {
        var construction = block.GetComponent<ConstructionSite>();
        if (!block.IsFinished || construction is null || block.AllComponents.OfType<Inventory>()
                .Any(inventory => !ReferenceEquals(inventory, construction.Inventory) && !inventory.IsEmpty))
            throw new NotSupportedException("Full-cost reconstruction requires a finished building with no surviving inventory.");
        // Finished sites retain their already-paid construction backing. This is body material,
        // not withdrawable stock or salvage. Native deletion discards it with recovery disabled.
        var backing = construction.Inventory.Stock.Select(item => new TimberbornBurnDamageResourceStack(item.GoodId, item.Amount))
            .OrderBy(item => item.ResourceId, StringComparer.Ordinal).ToArray();
        if (!backing.SequenceEqual(TimberbornConstructionMaterials.Read(block.GetComponent<Building>().Spec)))
            throw new NotSupportedException("Original construction backing does not match its fully paid native cost.");
        var terrain = new HashSet<Vector3Int>(); var supported = new HashSet<BlockObject>();
        _physics.GetTerrainAndBlockObjectStack(new[] { block }, terrain, supported);
        if (terrain.Count != 0 || supported.Any(item => !ReferenceEquals(item, block)))
            throw new NotSupportedException("Owned reconstruction of structural dependents requires separate accounting.");
    }
}
