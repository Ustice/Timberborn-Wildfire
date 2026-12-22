using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.FireBell;

public sealed class BorrowedDutyWorkplaceBehavior : WorkplaceBehavior, IAwakableComponent, IUpdatableComponent
{
    private readonly BorrowedDutyFixture _fixture;
    private readonly FireBellMobilization _mobilization;
    private readonly BorrowedDutyWorkplaceOrder _order = new();
    private Workplace _workplace = null!;

    public BorrowedDutyWorkplaceBehavior(BorrowedDutyFixture fixture, FireBellMobilization mobilization)
    {
        _fixture = fixture;
        _mobilization = mobilization;
    }

    internal bool IsArmed => _fixture.IsArmedAt(_workplace) || _mobilization.IsArmedAt(_workplace);

    public void Awake() => _workplace = GetComponent<Workplace>();
    public void Update() => _order.Update(_workplace, this, IsArmed);

    public override Decision Decide(BehaviorAgent agent)
    {
        var executor = agent.GetComponent<BorrowedDutyExecutor>();
        if (executor is null || !TryAccept(executor)) return Decision.ReleaseNow();

        // The volunteer owns the trip now. The next worker can resume normal jobs.
        _order.Restore();
        return agent.GetComponent<BorrowedDutyBehavior>().Own(executor);
    }

    private bool TryAccept(BorrowedDutyExecutor executor) =>
        _fixture.TryOffer(_workplace, executor) || _mobilization.TryOffer(_workplace, executor);
}
