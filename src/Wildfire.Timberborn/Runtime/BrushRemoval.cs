using Timberborn.BlockSystem;
using Timberborn.Demolishing;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;

namespace Wildfire.Timberborn.Runtime;

// Damage is exactly the number of fuel bands consumed. Only exhausted
// obstacles wait here. The damage ledger survives a blocked removal or save.
internal sealed class BrushRemoval
{
    private readonly Func<Guid, bool> _tryRemove;
    private readonly HashSet<TimberbornBurnDamageTargetKey> _pending = new();

    internal BrushRemoval(Func<Guid, bool> tryRemove) => _tryRemove = tryRemove;

    internal static bool IsObstacle(EntityComponent entity) =>
        entity.GetComponent<TemplateSpec>()?.TemplateName == TimberbornBrush.Profile.SpecId &&
        entity.GetComponent<Demolishable>();

    internal static BrushRemoval ForSettlement(EntityRegistry entities, EntityService service) => new(id =>
    {
        var entity = entities.GetEntity(id);
        if (entity is null || entity.Deleted) return true;
        if (!entity || !entity.Initialized || entity.EntityId != id || !IsObstacle(entity))
            throw new InvalidOperationException("Exhausted brush lost its native obstacle identity.");
        var block = entity.GetComponent<BlockObject>();
        if (!block.Positioned || block.IsPreview || !block.CanDelete()) return false;
        // Native deletion releases any demolition job and removes the soil barriers.
        service.Delete(entity.GetComponent<Demolishable>());
        return true;
    });

    internal void Restore(TimberbornBurnDamageService damage)
    {
        _pending.Clear();
        foreach (var state in damage.States.Values)
            if (Spent(state)) _pending.Add(state.TargetKey);
    }

    internal void AfterStep(TimberbornBurnDamageService damage)
    {
        if (damage.LastAppliedEventsByTargetKey.Count > 0)
            foreach (var hit in damage.LastAppliedEventsByTargetKey)
                if (damage.TryGetState(hit.Key, out var state) && Spent(state)) _pending.Add(hit.Key);
        if (_pending.Count == 0) return;

        foreach (var key in _pending.ToArray())
        {
            if (!TimberbornBurnDamageIdentity.TryGetEntity(key.StableId, NativeBurnTargetFamily.Brush, out var id))
                throw new InvalidOperationException("Exhausted brush requires a native owner.");
            if (!damage.TryGetState(key, out var state) || !Spent(state) || _tryRemove(id))
                _pending.Remove(key);
        }
    }

    private static bool Spent(TimberbornBurnDamageTargetState state) =>
        state.TargetKind == TimberbornBurnDamageTargetKind.Brush && state.IsFullyDamaged;
}
