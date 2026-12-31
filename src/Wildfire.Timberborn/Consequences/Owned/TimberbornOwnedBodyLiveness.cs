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
    private RegisteredOwner[] _registered = Array.Empty<RegisteredOwner>();
    private readonly record struct RegisteredOwner(Guid Id, EntityComponent? Entity);

    internal bool TryCheckRegistered(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        if (!SettledFieldWorker.CanReadEntities(owners.Count)) return false;
        var revision = NativeRegistryRevision.Capture(_entities);
        if (ReferenceEquals(_owners, owners) && revision.Matches(_revision))
        {
            CheckLive(owners);
            return true;
        }

        // The worker only reads managed references and fields. A failed
        // refresh cannot leave a partly populated index eligible for reuse.
        _owners = null;
        Refresh(owners);
        _revision = revision;
        _owners = owners;
        return true;
    }

    private void CheckLive(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        int count = owners.Count;
        for (int i = 0; i < count; i++)
        {
            ref readonly var row = ref _registered[i];
#if WILDFIRE_VERIFY_PROJECTION
            if (!ReferenceEquals(row.Entity, ReadRegistered(owners[i])))
                throw new InvalidOperationException("Registered native owner changed without a registry revision.");
#endif
            if (row.Entity is null) continue;
            RequireActive(row.Id, row.Entity);
            RequireValid(row.Entity);
        }
    }

    private void Refresh(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        // Leave room for new plants without reallocating on each birth.
        int count = owners.Count;
        if (_registered.Length < count) _registered = new RegisteredOwner[count + 128];
        else Array.Clear(_registered, count, _registered.Length - count);
        // Give the worker more lookups. The game thread also checks Unity
        // validity on its own range before joining, then on the worker's range.
        int split = count - count / 3;
        int first = SettledFieldWorker.ReadAlongside(() =>
        {
            for (int i = 0; i < split; i++) _registered[i] = Bind(owners[i]);
            return split;
        }, () =>
        {
            for (int i = split; i < count; i++)
            {
                var row = Bind(owners[i]);
                _registered[i] = row;
                if (row.Entity is not null) RequireValid(row.Entity);
            }
        });
        for (int i = 0; i < first; i++)
            if (_registered[i].Entity is { } entity) RequireValid(entity);
    }

    private RegisteredOwner Bind(OwnedConsequenceOwner owner) => new(owner.EntityId, ReadRegistered(owner));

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
