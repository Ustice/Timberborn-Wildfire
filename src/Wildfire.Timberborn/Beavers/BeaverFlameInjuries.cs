using Timberborn.Beavers;
using Timberborn.Characters;
using Timberborn.Effects;
using Timberborn.EntitySystem;
using Timberborn.NeedSystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Beavers;

// Keep the physical contact separate from smoke reactions and visual intensity.
// Look up native needs only for residents in direct contact.
internal sealed class BeaverFlameInjuries
{
    private readonly List<Guid> _touching = new();
    private readonly List<FlameContact> _contacts = new();
    private readonly FlameExposure _exposure = new();

    internal void Clear() => _exposure.Clear();
    internal string? Encode() => _exposure.Encode();
    internal void Restore(string saved) => _exposure.Restore(saved);

    internal void Observe(EntityRegistry registry, TimberbornComputeFireSimulator simulator,
        uint tick, TimberbornBeaverPositionSnapshot residents)
    {
        _touching.Clear();
        if (residents.IsAvailable) simulator.FindFlameContacts(tick, residents.Beavers, _touching);
        _contacts.Clear();
        foreach (Guid id in _touching)
        {
            if (Eligible(registry, id) is not { } needs) continue;
            bool wet = needs.HasNeed("WetFur") && needs.GetNeedWellbeing("WetFur") > 0;
            bool insulated = needs.TryGetComponent(out WardenExecutor warden) && warden.WearingGear;
            _contacts.Add(new(id, wet) { Insulated = insulated });
#if WILDFIRE_STAGE_TRACE
            UnityEngine.Debug.Log($"wildfire_flame_contact tick={tick} id={id} wet={wet}" +
                (insulated ? " insulated=True" : ""));
#endif
        }

        Deliver(registry, tick, _exposure.Advance(tick, _contacts));
    }

    private static void Deliver(EntityRegistry registry, uint tick, IReadOnlyList<Guid> injuries)
    {
        for (int i = 0; i < injuries.Count; i++)
        {
            Guid id = injuries[i];
            try
            {
                // A previous effect can fire native callbacks. Never overwrite
                // an existing injury or apply the same exposure twice.
                if (Eligible(registry, id) is not { } needs) continue;
                needs.ApplyEffect(new InstantEffect("Injury", -.25f, 1));
#if WILDFIRE_STAGE_TRACE
                UnityEngine.Debug.Log($"wildfire_flame_injury tick={tick} id={id} points={needs.GetNeedPoints("Injury"):R}");
#endif
            }
            catch (Exception error) { throw new TimberbornBeaverFieldDeliveryException(id.ToString(), error); }
        }
    }

    private static NeedManager? Eligible(EntityRegistry registry, Guid id)
    {
        var entity = registry.GetEntity(id);
        if (entity is null || entity.Deleted || !entity.TryGetComponent(out Beaver _) ||
            !entity.TryGetComponent(out Character character) || !character.Alive ||
            !entity.TryGetComponent(out NeedManager needs) || !needs.HasNeed("Injury") ||
            needs.GetNeedPoints("Injury") != 0) return null;
        return needs;
    }
}
