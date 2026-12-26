using Timberborn.BaseComponentSystem;
using Timberborn.Beavers;
using Timberborn.BehaviorSystem;
using Timberborn.EntitySystem;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireResponse;

// A refused ash trip can leave the same road open to an idle walk.
// Only guard that last fallback, after hauling, plants and ash have declined.
public sealed class GathererEntry : WorkplaceBehavior, IAwakableComponent, IPostLoadableEntity
{
    private readonly FireSafetyField _field;
    private Workplace _flag = null!;
    private PostEntry _entry = null!;

    public GathererEntry(FireSafetyField field) => _field = field;

    public void Awake()
    {
        _flag = GetComponent<Workplace>();
        _entry = new(_field, _flag);
    }

    public void PostLoadEntity() => WorkplaceJobOrder.PlaceEntry(_flag, this);

    public override Decision Decide(BehaviorAgent agent) =>
        _field.ResponseEnabled && WorkplaceJobOrder.BeforeIdle(_flag, this) &&
        agent.GetComponent<BeaverSpec>() != null && ResponseWorkplace.FreeToWalk(agent)
            ? _entry.GuardIdleEntry(agent)
            : _entry.ReleaseToNativeWork();
}
