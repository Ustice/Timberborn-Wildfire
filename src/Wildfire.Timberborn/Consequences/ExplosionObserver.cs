using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Explosions;
using Timberborn.SingletonSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

// Native Dynamite deletes itself synchronously, clears IsTriggered,
// then posts a positionless DynamiteDetonatedEvent. The core's TilesExplosion
// event does not identify dynamite. Keep only a coordinate until confirmation.
public sealed class ExplosionObserver : ILoadableSingleton, IUnloadableSingleton
{
    private readonly EventBus _events;
    private readonly TimberbornFireRuntime _runtime;
    private Vector3Int? _candidate;

    public ExplosionObserver(EventBus events, TimberbornFireRuntime runtime)
    {
        _events = events;
        _runtime = runtime;
    }

    public void Load() => _events.Register(this);

    public void Unload()
    {
        _events.Unregister(this);
        _candidate = null;
    }

    [OnEvent]
    public void OnDeleted(EntityDeletedEvent deleted)
    {
        _candidate = null;
        var entity = deleted.Entity;
        // An unblocked UnstableCore triggers its explosion on deletion even if
        // a different explosion caused it. One deletion per core avoids repeating
        // the effect for every expanding TilesExplosion ring.
        if (entity.TryGetComponent<UnstableCore>(out var core))
        {
            if (_runtime.FireResponseEnabled && _runtime.InitializedGrid is { } grid &&
                core.GetComponent<UnstableCoreExplosionBlocker>() is { ExplosionBlocked: false } &&
                entity.TryGetComponent<BlockObject>(out var site) && !site.IsPreview)
            {
                foreach (var slot in TimberbornNativeMaterialFootprint.Project(site.Blocks, site.Placement, grid))
                    _runtime.FlashCore(slot.CellIndex);
            }
            return;
        }
        if (entity.TryGetComponent<Dynamite>(out var dynamite) && dynamite.IsTriggered &&
            entity.TryGetComponent<BlockObject>(out var block))
            _candidate = block.Coordinates;
    }

    [OnEvent]
    public void OnDetonated(DynamiteDetonatedEvent _)
    {
        if (_candidate is not { } position) return;
        _candidate = null;
        if (!_runtime.FireResponseEnabled || _runtime.InitializedGrid is not { } grid ||
            !TimberbornEntityComponentCells.IsInsideGrid(position, grid) || !_runtime.TryObserveFireField(out var field)) return;
        int index = grid.ToIndex(position.x, position.y, position.z);
        var air = WildfireTransportFieldState.Unpack(field.TransportFields[index]);
        if (ExplosionSmoke.Demolition(index, air) is { } change) _runtime.RegisterChange(change, "demolition_smoke");
    }
}
