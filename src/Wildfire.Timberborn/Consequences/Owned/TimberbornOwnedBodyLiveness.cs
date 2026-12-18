using System.Buffers;
using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.Consequences;

public sealed class TimberbornOwnedBodyLiveness : ITimberbornOwnedBodyLiveness
{
    private readonly EntityRegistry _entities;
    public TimberbornOwnedBodyLiveness(EntityRegistry entities) => _entities = entities ?? throw new ArgumentNullException(nameof(entities));
    public bool IsLive(Guid entityId) => ObservePresence(entityId) == TimberbornOwnedBodyPresence.Live;

    // Called only in a settled dispatch. The worker reads the managed
    // registry and entity fields. Unity object validity stays on the caller.
    // No entity reference survives this check, even when a reader fails.
    internal bool TryCheckRegistered(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        if (!SettledFieldWorker.CanReadEntities(owners.Count)) return false;
        int split = owners.Count / 2;
        var live = ArrayPool<EntityComponent>.Shared.Rent(split);
        try
        {
            int ReadRegistry()
            {
                int count = 0;
                for (int i = 0; i < split; i++)
                    if (ReadRegistered(owners[i]) is { } entity) live[count++] = entity;
                return count;
            }

            void CheckRemaining()
            {
                for (int i = split; i < owners.Count; i++)
                    if (ReadRegistered(owners[i]) is { } entity) RequireValid(entity);
            }

            int count = SettledFieldWorker.ReadAlongside(ReadRegistry, CheckRemaining, out _);
            for (int i = 0; i < count; i++) RequireValid(live[i]);
            return true;
        }
        finally
        {
            ArrayPool<EntityComponent>.Shared.Return(live, clearArray: true);
        }
    }

    private EntityComponent? ReadRegistered(OwnedConsequenceOwner owner)
    {
        var entity = _entities.GetEntity(owner.EntityId);
        if (owner.Retention == OwnedBodyRetention.RetiredNativeOwner)
        {
            if (entity is not null) throw new InvalidOperationException("Retired owner is still present in the native registry.");
            return null;
        }
        if (entity is null || entity.EntityId != owner.EntityId || entity.Deleted || !entity.Initialized)
            throw new InvalidOperationException("Retained owner is missing or inactive.");
        return entity;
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
