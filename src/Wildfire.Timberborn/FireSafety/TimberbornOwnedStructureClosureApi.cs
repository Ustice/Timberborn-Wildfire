using Timberborn.BlockingSystem;
using Timberborn.BlockSystem;
using Timberborn.TemplateSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Wildfire.Timberborn.Visuals;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>One fire token per exact native building. Never resolves a replacement by cell or name.</summary>
public sealed class TimberbornOwnedStructureClosureApi : ITimberbornOwnedStructureClosureApi
{
    private readonly EntityRegistry _entities;
    private readonly Dictionary<Guid, Binding> _bindings = new();
    private readonly List<Guid> _deleted = new();
    private readonly List<(TimberbornOwnedStructureClosure Request, Target? Target)> _resolved = new();
    private readonly StructureIconSpacing _icons = new();
    // The session normally supplies the same owners in Guid order. A slot
    // suggests a component to check, never the identity of the native owner.
    private OwnedStructureFireStatus?[] _statuses = Array.Empty<OwnedStructureFireStatus?>();
    private bool _synchronizing;
    internal StructureScorch? Scorch { private get; set; }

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
        if (_synchronizing) throw new InvalidOperationException("Cannot reenter structure closure during a native callback.");
        _synchronizing = true;
        try
        {
            // Resolve the entire request before allowing the first native callback.
            int count = structures.Count;
            // Session requests arrive in strictly increasing Guid order.
            // Only an unordered caller needs a separate membership index.
            HashSet<Guid>? seen = null;
            Guid previous = Guid.Empty;
            if (_resolved.Capacity < count) _resolved.Capacity = count;
            if (_statuses.Length != count) Array.Resize(ref _statuses, count);
            for (int i = 0; i < count; i++)
            {
                var request = structures[i];
                var id = request.EntityId;
                if (seen is null && previous.CompareTo(id) > 0)
                {
                    seen = new HashSet<Guid>(count);
                    foreach (var prior in _resolved) seen.Add(prior.Request.EntityId);
                }
                if (id == Guid.Empty || id == previous || seen?.Add(id) == false)
                    throw new ArgumentException("Structure closure requires unique native owners.", nameof(structures));
                previous = id;
                var target = ResolveTarget(id, i);
                _statuses[i] = target?.Status;
                if (request.Closed && target is { } current && current.Status.HasMarker(request.Dangerous))
                    target = current with { Grouped = ShareMarker(current, request.Dangerous) };
                _resolved.Add((request, target));
            }
            return ApplyResolved();
        }
        catch
        {
            _statuses = Array.Empty<OwnedStructureFireStatus?>();
            throw;
        }
        finally
        {
            // Never carry a resolved request or its marker decision into another pass.
            _resolved.Clear();
            _icons.Clear();
            _deleted.Clear();
            _synchronizing = false;
        }
    }

    private bool ShareMarker(Target current, bool dangerous)
    {
        if (!current.Entity.TryGetComponent<BlockObject>(out var block) ||
            current.Entity.GetComponent<TemplateSpec>().TemplateName == "Path")
            return false;
        var position = block.Coordinates;
        return !_icons.TryPlace(position.x, position.y, dangerous);
    }

    private TimberbornOwnedStructureClosureResult ApplyResolved()
    {
        int closed = 0, open = 0, unavailable = 0;
        bool callbacksPossible = false;
        foreach (var (request, target) in _resolved)
        {
            if (target is not { } current) { unavailable++; continue; }
            // No native writes on a quiet pass. From the first write onwards a
            // callback could have replaced any later target or changed its status.
            if (callbacksPossible) RequireSameTarget(request.EntityId, current);
            bool damageChanged = current.Status.Damaged != request.Damaged;
            if (_bindings.TryGetValue(request.EntityId, out var binding))
            {
                if (!ReferenceEquals(binding.Entity, current.Entity) || !ReferenceEquals(binding.Blockable, current.Blockable))
                    throw new InvalidOperationException("An owned closure binding cannot transfer to a replacement.");
            }
            else if (request.Closed)
            {
                binding = new(current.Entity, current.Blockable, new ConstructionFireBlock(current.Blockable));
                _bindings.Add(request.EntityId, binding);
                // A new renderer may meet an already active native status.
                damageChanged = request.Damaged;
            }
            if (binding is not null && binding.Token.Blocked != request.Closed)
            {
                callbacksPossible = true;
                binding.Token.SetBlocked(request.Closed);
                RequireSameTarget(request.EntityId, current);
            }
            // Existing markers were placed in the resolution pass. This keeps
            // an icon anchored until its owner cools, is replaced or disappears.
            bool grouped = request.Closed && (current.Grouped ?? ShareMarker(current, request.Dangerous));
            if (!current.Status.Matches(request.Damaged, request.Dangerous, grouped))
            {
                callbacksPossible = true;
                ApplyStatus(request, current, grouped);
            }
            if (damageChanged)
            {
                if (request.Damaged) Scorch?.Damaged(current.Entity);
                else Scorch?.Clear(request.EntityId);
            }
            if (request.Closed) closed++; else open++;
        }
        // Deleted owners need no release; retaining their tokens would keep the dead native graphs alive.
        foreach (var id in _bindings.Keys)
            if (_entities.GetEntity(id) is null) _deleted.Add(id);
        foreach (var id in _deleted)
        {
            Scorch?.Clear(id);
            _bindings.Remove(id);
        }
        return new(closed, open, unavailable);
    }

    // Live reset and development-session discard run under the shared
    // mutation guard. An unblock callback must not redirect the status clear.
    public void Release()
    {
        _statuses = Array.Empty<OwnedStructureFireStatus?>();
        foreach (var (id, binding) in _bindings)
        {
            if (ResolveTarget(id) is not { } current || !ReferenceEquals(current.Entity, binding.Entity)) continue;
            Scorch?.Clear(id);
            binding.Token.SetBlocked(false);
            RequireSameTarget(id, current);
            ApplyStatus(new(id, false, false), current, grouped: false);
        }
        _bindings.Clear();
    }

    // Allocate the callback only for a status change, outside the quiet scan.
    private void ApplyStatus(TimberbornOwnedStructureClosure request, Target target, bool grouped) =>
        target.Status.Apply(request.Damaged, request.Dangerous, grouped,
            () => RequireSameTarget(request.EntityId, target));

    private readonly record struct Target(EntityComponent Entity, BlockableObject Blockable, OwnedStructureFireStatus Status,
        bool? Grouped = null);

    private void RequireSameTarget(Guid id, Target previous)
    {
        if (ResolveTarget(id) is not { } current || !ReferenceEquals(previous.Entity, current.Entity) ||
            !ReferenceEquals(previous.Blockable, current.Blockable) || !ReferenceEquals(previous.Status, current.Status))
            throw new InvalidOperationException("Native structure changed during closure delivery.");
    }

    private EntityComponent? Resolve(Guid id) => ResolveTarget(id)?.Entity;

    // When a build or demolition shifts the order, surviving buildings
    // can still use their own links after looking up the status again.
    private OwnedStructureFireStatus? PreviousStatus(EntityComponent entity, int slot)
    {
        var hint = _statuses[slot];
        return ReferenceEquals(hint?.ClosureComponents?.Entity, entity)
            ? hint : entity.GetComponent<OwnedStructureFireStatus>();
    }

    // Only the initial read can reuse component links. Once a write could
    // have called back into the game, resolve all three components again.
    private Target? ResolveTarget(Guid id, int slot = -1)
    {
        var entity = _entities.GetEntity(id);
        if (entity is null || !entity || entity.Deleted || !entity.Initialized) return null;
        if (entity.EntityId != id) throw new InvalidOperationException("Native registry returned the wrong structure identity.");
        if (slot >= 0 && PreviousStatus(entity, slot) is { } current &&
            current.ClosureComponents is { } links && links.Matches(entity, current))
        {
#if WILDFIRE_VERIFY_PROJECTION
            if (ResolveTarget(id) is not { } full || !ReferenceEquals(full.Entity, entity) ||
                !ReferenceEquals(full.Status, current) || !ReferenceEquals(full.Blockable, links.Blockable))
                throw new InvalidOperationException("Structure closure differs from a fresh native lookup.");
#endif
            return new Target(entity, links.Blockable, current);
        }
        if (!entity.TryGetComponent<Building>(out var building) || !entity.TryGetComponent<BlockableObject>(out var blockable)) return null;
        if (!entity.TryGetComponent<OwnedStructureFireStatus>(out var status))
            throw new InvalidOperationException("Owned structure status component is missing.");
        if (!ReferenceEquals(building.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(blockable.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(status.GetComponent<EntityComponent>(), entity))
            throw new InvalidOperationException("Structure closure components belong to another native body.");
        if (slot >= 0)
            status.ClosureComponents = StructureClosureComponents.Capture(entity, building, blockable, status);
        return new Target(entity, blockable, status);
    }

    private sealed record Binding(EntityComponent Entity, BlockableObject Blockable, ConstructionFireBlock Token);
}
