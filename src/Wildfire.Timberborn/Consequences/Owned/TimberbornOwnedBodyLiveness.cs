using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.Consequences;

public sealed class TimberbornOwnedBodyLiveness : ITimberbornOwnedBodyLiveness
{
    private readonly EntityRegistry _entities;
    public TimberbornOwnedBodyLiveness(EntityRegistry entities) => _entities = entities ?? throw new ArgumentNullException(nameof(entities));
    public bool IsLive(Guid entityId) => ObservePresence(entityId) == TimberbornOwnedBodyPresence.Live;

    // Keep one ordered index per settlement. A hit still reads every live
    // ID, lifecycle flag and Unity object. Retired slots were proved absent
    // when this exact owner list was bound to the registry revision.
    private IReadOnlyList<OwnedConsequenceOwner>? _owners;
    private NativeRegistryRevision _revision;
    private EntityComponent?[] _registered = Array.Empty<EntityComponent?>();

    internal bool TryCheckRegistered(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        if (!SettledFieldWorker.CanReadEntities(owners.Count)) return false;
        var revision = NativeRegistryRevision.Capture(_entities);
        if (ReferenceEquals(_owners, owners) && revision.Matches(_revision))
        {
            for (int i = 0; i < owners.Count; i++)
            {
                var entity = _registered[i];
#if WILDFIRE_VERIFY_PROJECTION
                if (!ReferenceEquals(entity, ReadRegistered(owners[i])))
                    throw new InvalidOperationException("Registered native owner changed without a registry revision.");
#endif
                if (entity is null) continue;
                RequireActive(owners[i].EntityId, entity);
                RequireValid(entity);
            }
            return true;
        }

        // The worker only reads managed references and fields. A failed
        // refresh cannot leave a partly populated index eligible for reuse.
        _owners = null;
        if (_registered.Length < owners.Count) _registered = new EntityComponent?[owners.Count];
        else Array.Clear(_registered, owners.Count, _registered.Length - owners.Count);
        int split = owners.Count / 2;
        SettledFieldWorker.ReadAlongside(() =>
        {
            for (int i = 0; i < split; i++) _registered[i] = ReadRegistered(owners[i]);
            return split;
        }, () =>
        {
            for (int i = split; i < owners.Count; i++)
                if ((_registered[i] = ReadRegistered(owners[i])) is { } entity) RequireValid(entity);
        }, out _);
        for (int i = 0; i < split; i++)
            if (_registered[i] is { } entity) RequireValid(entity);
        _revision = revision;
        _owners = owners;
        return true;
    }

    private EntityComponent? ReadRegistered(OwnedConsequenceOwner owner)
    {
        var entity = _entities.GetEntity(owner.EntityId);
        if (owner.Retention == OwnedBodyRetention.RetiredNativeOwner)
        {
            if (entity is not null) throw new InvalidOperationException("Retired owner is still present in the native registry.");
            return null;
        }
        RequireActive(owner.EntityId, entity);
        return entity;
    }

    private static void RequireActive(Guid id, EntityComponent? entity)
    {
        if (entity is null || entity.EntityId != id || entity.Deleted || !entity.Initialized)
            throw new InvalidOperationException("Retained owner is missing or inactive.");
    }

    private static void RequireValid(EntityComponent entity)
    {
        if (!entity) throw new InvalidOperationException("Retained owner is missing or inactive.");
    }

    public TimberbornOwnedBodyPresence ObservePresence(Guid entityId)
    {
        if (entityId == Guid.Empty) throw new ArgumentException("Owned body requires a native identity.", nameof(entityId));
        var entity = _entities.GetEntity(entityId);
        if (entity is null) return TimberbornOwnedBodyPresence.Absent;
        if (entity.EntityId != entityId) throw new InvalidOperationException("Native registry returned the wrong body identity.");
        if (entity.Deleted) return TimberbornOwnedBodyPresence.Deleted;
        if (!entity.Initialized) return TimberbornOwnedBodyPresence.Uninitialized;
        return entity ? TimberbornOwnedBodyPresence.Live : TimberbornOwnedBodyPresence.InvalidNativeReference;
    }
}
