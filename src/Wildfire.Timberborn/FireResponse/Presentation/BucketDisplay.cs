using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.FireResponse.Presentation;

internal enum BucketView { Hidden, Empty, Full }

internal static class BucketDisplay
{
    internal static BucketView For(BorrowedDutyPhase phase, bool onDuty, bool alive, bool carryingGoods, bool loaded)
    {
        if (!onDuty || !alive || carryingGoods || phase is not (BorrowedDutyPhase.FetchingWater or
            BorrowedDutyPhase.AwaitingCredit or BorrowedDutyPhase.ApproachingFire or
            BorrowedDutyPhase.AwaitingApplication or BorrowedDutyPhase.Returning)) return BucketView.Hidden;
        return loaded ? BucketView.Full : BucketView.Empty;
    }
}
