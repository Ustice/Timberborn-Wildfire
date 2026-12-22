using Bindito.Core;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.FireBell;

// The first question controls job order. Only the second can start a trip.
internal sealed record BrigadeOffers(
    Func<Workplace, bool> IsArmedAt,
    Func<Workplace, BorrowedDutyExecutor, bool> TryOffer);

// Choose the source once per settlement. These callbacks still check live
// consent and eligibility on every call.
internal sealed class BrigadeOfferProvider : IProvider<BrigadeOffers>
{
    private readonly FireBellMobilization _bells;
    private readonly BorrowedDutyFixture _trial;

    public BrigadeOfferProvider(FireBellMobilization bells, BorrowedDutyFixture trial) =>
        (_bells, _trial) = (bells, trial);

    public BrigadeOffers Get()
    {
        if (!_trial.AdmissionsEnabled) return new(_bells.IsArmedAt, _bells.TryOffer);

        // A declined trial leaves the real alarm available on this same turn.
        return new(
            workplace => _trial.IsArmedAt(workplace) || _bells.IsArmedAt(workplace),
            (workplace, actor) => _trial.TryOffer(workplace, actor) || _bells.TryOffer(workplace, actor));
    }
}
