using Timberborn.BlockingSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>One fire token per exact native building. Never resolves a replacement by cell or name.</summary>
public sealed class TimberbornOwnedStructureClosureApi : ITimberbornOwnedStructureClosureApi
{
    private readonly EntityRegistry _entities;
    private readonly Dictionary<Guid, Binding> _bindings = new();

    public TimberbornOwnedStructureClosureApi(EntityRegistry entities) =>
        _entities = entities ?? throw new ArgumentNullException(nameof(entities));

    internal string Describe(Guid id)
    {
        var entity = Resolve(id);
        if (entity is null) return "structure_closure_available=false";
        bool fireBlocked = _bindings.TryGetValue(id, out var binding) &&
            ReferenceEquals(binding.Entity, entity) && binding.Token.Blocked;
        bool playerPaused = entity.TryGetComponent<PausableBuilding>(out var pause) && pause.Paused;
        return $"structure_closure_available=true fire_blocked={fireBlocked} " +
            $"native_unblocked={entity.GetComponent<BlockableObject>().IsUnblocked} player_paused={playerPaused} " +
            entity.GetComponent<OwnedStructureFireStatus>().Describe();
    }

    public TimberbornOwnedStructureClosureResult Synchronize(IReadOnlyList<TimberbornOwnedStructureClosure> structures)
    {
        if (structures.Any(item => item.EntityId == Guid.Empty) || structures.Select(item => item.EntityId).Distinct().Count() != structures.Count)
            throw new ArgumentException("Structure closure requires unique native owners.", nameof(structures));
        // Resolve every owner before the first callback can change native state.
        var resolved = structures.Select(item => (Request: item, Entity: Resolve(item.EntityId))).ToArray();
        int closed = 0, open = 0, unavailable = 0;
        foreach (var item in resolved)
        {
            var entity = item.Entity;
            if (entity is null) { unavailable++; continue; }
            if (!ReferenceEquals(entity, Resolve(item.Request.EntityId)))
                throw new InvalidOperationException("Native structure changed during closure delivery.");
            var blockable = entity.GetComponent<BlockableObject>();
            if (_bindings.TryGetValue(item.Request.EntityId, out var binding))
            {
                if (!ReferenceEquals(binding.Entity, entity) || !ReferenceEquals(binding.Blockable, blockable))
                    throw new InvalidOperationException("An owned closure binding cannot transfer to a replacement.");
            }
            else if (item.Request.Closed)
            {
                binding = new(entity, blockable, new ConstructionFireBlock(blockable));
                _bindings.Add(item.Request.EntityId, binding);
            }
            binding?.Token.SetBlocked(item.Request.Closed);
            entity.GetComponent<OwnedStructureFireStatus>().Apply(item.Request.Damaged, item.Request.Dangerous);
            if (item.Request.Closed) closed++; else open++;
        }
        // Deleted owners need no release; retaining their tokens would keep the dead native graphs alive.
        foreach (var id in _bindings.Keys.Where(id => _entities.GetEntity(id) is null).ToArray()) _bindings.Remove(id);
        return new(closed, open, unavailable);
    }

    /// <summary>Explicit development-session discard only, under the shared mutation guard.</summary>
    public void Release()
    {
        foreach (var pair in _bindings)
            if (ReferenceEquals(Resolve(pair.Key), pair.Value.Entity))
            {
                pair.Value.Token.SetBlocked(false);
                pair.Value.Entity.GetComponent<OwnedStructureFireStatus>().Apply(false, false);
            }
        _bindings.Clear();
    }

    private EntityComponent? Resolve(Guid id)
    {
        var entity = _entities.GetEntity(id);
        if (entity is null || !entity || entity.Deleted || !entity.Initialized) return null;
        if (entity.EntityId != id) throw new InvalidOperationException("Native registry returned the wrong structure identity.");
        if (!entity.TryGetComponent<Building>(out var building) || !entity.TryGetComponent<BlockableObject>(out var blockable)) return null;
        if (!entity.TryGetComponent<OwnedStructureFireStatus>(out var status))
            throw new InvalidOperationException("Owned structure status component is missing.");
        if (!ReferenceEquals(building.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(blockable.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(status.GetComponent<EntityComponent>(), entity))
            throw new InvalidOperationException("Structure closure components belong to another native body.");
        return entity;
    }

    private sealed record Binding(EntityComponent Entity, BlockableObject Blockable, ConstructionFireBlock Token);
}
