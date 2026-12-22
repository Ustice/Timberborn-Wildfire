using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.FireBell;

// Select the offer source once per settlement. The workplace still checks
// current consent and eligibility every time it asks about a job.
internal sealed class BrigadeOffers
{
    internal readonly Func<Workplace, bool> IsArmedAt;
    internal readonly Func<Workplace, BorrowedDutyExecutor, bool> TryOffer;

    public BrigadeOffers(FireBellMobilization bells, BorrowedDutyFixture trial)
    {
        if (!trial.AdmissionsEnabled)
        {
            IsArmedAt = bells.IsArmedAt;
            TryOffer = bells.TryOffer;
            return;
        }

        // A declined trial leaves the real alarm available on this same turn.
        IsArmedAt = workplace => trial.IsArmedAt(workplace) || bells.IsArmedAt(workplace);
        TryOffer = (workplace, actor) => trial.TryOffer(workplace, actor) || bells.TryOffer(workplace, actor);
    }
}
