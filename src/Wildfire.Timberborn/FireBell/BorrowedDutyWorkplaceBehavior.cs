using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.FireBell;

public sealed class BorrowedDutyWorkplaceBehavior : WorkplaceBehavior, IAwakableComponent, IUpdatableComponent
{
    private readonly BrigadeOffers _offers;
    private BorrowedDutyWorkplaceOrder? _order;
    private Workplace _workplace = null!;

    internal BorrowedDutyWorkplaceBehavior(BrigadeOffers offers) => _offers = offers;

    internal bool IsArmed => _offers.IsArmedAt(_workplace);

    public void Awake() => _workplace = GetComponent<Workplace>();

    public void Update()
    {
        if (IsArmed) Promote();
        else RestoreOrder();
    }

    internal void Promote() => (_order ??= new()).Promote(_workplace, this);
    internal void RestoreOrder() => _order?.Restore();

    public override Decision Decide(BehaviorAgent agent)
    {
        var executor = agent.GetComponent<BorrowedDutyExecutor>();
        if (executor is null || !_offers.TryOffer(_workplace, executor)) return Decision.ReleaseNow();

        // The volunteer owns the trip now. The next worker can resume normal jobs.
        RestoreOrder();
        return agent.GetComponent<BorrowedDutyBehavior>().Own(executor);
    }
}
