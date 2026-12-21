using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// Only the keeper walks inside to take the watch. Volunteers returning
// unused water keep their own storage, route and reservation checks.
public sealed class KeeperEntry : WorkplaceBehavior, IAwakableComponent
{
    private readonly FireSafetyField _field;
    private FireBellStation _bell = null!;
    private PostEntry _entry = null!;

    public KeeperEntry(FireSafetyField field) => _field = field;

    public void Awake()
    {
        _bell = GetComponent<FireBellStation>();
        _entry = new(_field, GetComponent<Workplace>());
    }

    internal BlockedApproach? Obstruction => _entry.Obstruction;

    public override Decision Decide(BehaviorAgent agent)
    {
        if (_bell.Operational && ResponseWorkplace.FreeToWalk(agent))
            return _entry.WaitOrEnter(agent);

        _entry.Clear();
        return Decision.ReleaseNow();
    }
}
