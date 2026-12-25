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
internal sealed partial class BeaverFlameInjuries
{
    private readonly EntityRegistry _registry;
    private readonly List<FlameContact> _contacts = new();
    private readonly FlameExposure _exposure = new();

#if WILDFIRE_STAGE_TRACE
    private readonly ITimberbornFireLogSink _log;
#endif

    internal BeaverFlameInjuries(EntityRegistry registry, ITimberbornFireLogSink log)
    {
        _registry = registry;
#if WILDFIRE_STAGE_TRACE
        _log = log;
#endif
    }

    internal void Clear() => _exposure.Clear();
    internal string? Encode() => _exposure.Encode();
    internal void Restore(string saved) => _exposure.Restore(saved);

    internal void Advance(uint tick, List<Guid> touching)
    {
        _contacts.Clear();
        foreach (Guid id in touching)
        {
            if (Eligible(id) is not { } needs) continue;
            bool wet = needs.HasNeed("WetFur") && needs.GetNeedWellbeing("WetFur") > 0;
            bool insulated = needs.TryGetComponent(out WardenExecutor warden) && warden.WearingGear;
            var contact = new FlameContact(id, wet) { Insulated = insulated };
            _contacts.Add(contact);
            TraceContact(tick, contact);
        }

        var injuries = _exposure.Advance(tick, _contacts);
        for (int i = 0; i < injuries.Count; i++)
            Deliver(tick, injuries[i]);
    }

    private void Deliver(uint tick, Guid id)
    {
        NeedManager? needs;
        try
        {
            // A previous effect can fire native callbacks. Never overwrite
            // an existing injury or apply the same exposure twice.
            needs = Eligible(id);
            if (needs is null) return;
            needs.ApplyEffect(new InstantEffect("Injury", -.25f, 1));
        }
        catch (Exception error) { throw new TimberbornBeaverFieldDeliveryException(id.ToString(), error); }

        TraceInjury(tick, id, needs);
    }

    partial void TraceContact(uint tick, FlameContact contact);
    partial void TraceInjury(uint tick, Guid id, NeedManager needs);

    private NeedManager? Eligible(Guid id)
    {
        var entity = _registry.GetEntity(id);
        if (entity is null || entity.Deleted || !entity.TryGetComponent(out Beaver _) ||
            !entity.TryGetComponent(out Character character) || !character.Alive ||
            !entity.TryGetComponent(out NeedManager needs) || !needs.HasNeed("Injury") ||
            needs.GetNeedPoints("Injury") != 0) return null;
        return needs;
    }
}
