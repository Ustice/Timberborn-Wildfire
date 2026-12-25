using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BorrowedDutyProgressTests
{
    [Fact]
    public void CancellationAndElapsedDutySurviveReloadWithoutRestartingTrip()
    {
        var progress = new BorrowedDutyProgress(); progress.Begin(); progress.Advance(.75f); progress.RequestCancel();
        var restored = new BorrowedDutyProgress(); restored.Restore((int)progress.Phase, progress.Hours, progress.CancellationRequested);
        Assert.True(restored.CancellationRequested); Assert.Equal(.75f, restored.Hours);
        Assert.Throws<InvalidOperationException>(() => restored.Arrive(false));
        restored.Return(); restored.Finish(); Assert.Equal(BorrowedDutyPhase.Idle, restored.Phase);
    }

    [Fact]
    public void AnOfferCanWaitForOrdinaryWorkButCannotBypassNativeOwnershipAtLaunch()
    {
        var ready = new BorrowedDutyEligibility
        {
            EmployedAtDonor = true,
            SameDistrict = true,
            DuringWorkHours = true
        };
        Assert.True(ready.CanJoin);
        Assert.True(ready.CanReceiveOffer);
        foreach (var busy in new[] { ready with { CarriesGoods = true }, ready with { HasReservation = true },
            ready with { HasRunningExecutor = true } })
        {
            Assert.True(busy.CanReceiveOffer);
            Assert.False(busy.CanJoin);
        }

        foreach (var blocked in new[] { ready with { EmployedAtDonor = false }, ready with { SameDistrict = false },
            ready with { DuringWorkHours = false }, ready with { RefusesWork = true }, ready with { CriticalNeed = true },
            ready with { Mortal = true }, ready with { HoldsResponseWater = true }, ready with { ResourceStateUnsafe = true } })
        {
            Assert.False(blocked.CanReceiveOffer);
            Assert.False(blocked.CanJoin);
        }
    }
}
