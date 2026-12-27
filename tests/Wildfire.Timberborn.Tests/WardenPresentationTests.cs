using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireResponse.Presentation;

namespace Wildfire.Timberborn.Tests;

public sealed class WardenPresentationTests
{
    [Fact]
    public void FoamSwellsAtImpactThenFadesInPlaceBeforeTheNextShot()
    {
        var jet = WaterPulse.Sprayer;
        foreach (float lag in new[] { 0f, .5f, 1f })
        {
            float launch = jet.Release * lag;
            Assert.Equal(0, WardenFoam.Sample(launch, lag).Size);
            var flying = WardenFoam.Sample(launch + jet.Flight / 2, lag);
            Assert.Equal(.5f, flying.Travel, 5);
            Assert.Equal(0, flying.Burst);
            Assert.True(flying.Size > 0);

            var landed = WardenFoam.Sample(launch + jet.Impact + WaterPulse.Spray / 2, lag);
            Assert.Equal(1, landed.Travel);
            Assert.Equal(.5f, landed.Burst, 5);
            Assert.True(landed.Size > flying.Size);
            var fading = WardenFoam.Sample(launch + jet.Impact + WaterPulse.Spray * .75f, lag);
            Assert.InRange(fading.Opacity, .49f, .51f);
            Assert.True(fading.Size > flying.Size);
            Assert.Equal(0, WardenFoam.Sample(jet.Duration, lag).Opacity, 5);
        }
    }

    [Theory]
    [InlineData(false, false, "TankEmpty")]
    [InlineData(false, true, "TankEmpty")]
    [InlineData(true, false, "TankWater")]
    [InlineData(true, true, "TankFoam")]
    public void OnlyLoadedWaterCanSupplyTheSelectedWardensSprayer(bool loaded, bool primed, string expected) =>
        Assert.Equal("Wildfire.Warden." + expected, WardenStationPresentation.TankKey(loaded, primed));

    private static readonly WardenStationViewState Ready = new(false, true, true, true, 1, false,
        WardenPhase.Idle, WardenResponseReason.None) { WaterAvailable = true };

    [Theory]
    [InlineData(WardenResponseReason.NoFire)]
    [InlineData(WardenResponseReason.OutOfRange)]
    public void NewlyVisibleFireSupersedesAnEarlierClearSurvey(WardenResponseReason reason)
    {
        var previous = Ready with { Reason = reason };
        string Status(WardenStationViewState station) => WardenStationPresentation.StatusKey(station, fireInRange: true);
        Assert.Equal("Wildfire.Warden." + reason, WardenStationPresentation.StatusKey(previous));
        Assert.Equal("Wildfire.Warden.FireInRange", Status(previous));
        Assert.Equal("Wildfire.Warden.NoWater", Status(previous with { WaterAvailable = false }));
        Assert.Equal("Wildfire.Warden.OffDuty", Status(previous with { OffDuty = true }));
        Assert.Equal("Wildfire.Warden.Approaching", Status(previous with { Phase = WardenPhase.Approaching }));
    }

    [Theory]
    [InlineData(WardenResponseReason.None, "Ready")]
    [InlineData(WardenResponseReason.NoFire, "NoFire")]
    public void AssignmentDoesNotPutTheWardenInsideTheStation(WardenResponseReason reason, string atPost)
    {
        var away = Ready with { Reason = reason, AwayFromStation = true };
        var arrived = away with { AwayFromStation = false };
        Assert.Equal("Wildfire.Warden.Away", WardenStationPresentation.StatusKey(away));
        Assert.Equal("Wildfire.Warden.AwayDuringFire", WardenStationPresentation.StatusKey(away, true));
        Assert.Equal("Wildfire.Warden." + atPost, WardenStationPresentation.StatusKey(arrived));
        Assert.Equal("Wildfire.Warden.FireInRange", WardenStationPresentation.StatusKey(arrived, true));
    }

    [Fact]
    public void PresenceDoesNotHideAWorkingTripOrExplainAwayABlockedResponse()
    {
        var away = Ready with { AwayFromStation = true };
        string Status(WardenStationViewState state) => WardenStationPresentation.StatusKey(state, true);
        Assert.Equal("Wildfire.Warden.OffDuty", Status(away with { OffDuty = true }));
        Assert.Equal("Wildfire.Warden.NoEntry", Status(away with { EntryBlocked = true }));
        Assert.Equal("Wildfire.Warden.NoWater", Status(away with { WaterAvailable = false }));
        Assert.Equal("Wildfire.Warden.UnsafeRoute", Status(away with { Reason = WardenResponseReason.UnsafeRoute }));
        Assert.Equal("Wildfire.Warden.RestockingDuringFire", Status(away with { Restocking = true }));
        Assert.Equal("Wildfire.Warden.Fetching", Status(away with { Phase = WardenPhase.Fetching }));
        Assert.Equal("Wildfire.Warden.Returning", Status(away with { Phase = WardenPhase.Returning }));
        var distant = away with { Reason = WardenResponseReason.OutOfRange };
        Assert.Equal("Wildfire.Warden.OutOfRange", WardenStationPresentation.StatusKey(distant));
        Assert.Equal("Wildfire.Warden.AwayDuringFire", Status(distant));
    }

    [Fact]
    public void ADisconnectedStationExplainsThePathBeforeHiringWithoutHidingAReturnTrip()
    {
        var disconnected = Ready with { AssignedWorkers = 0, Disconnected = true };
        Assert.Equal("Wildfire.Warden.Disconnected", WardenStationPresentation.StatusKey(disconnected));
        Assert.Equal("Wildfire.Warden.Returning", WardenStationPresentation.StatusKey(
            disconnected with { Phase = WardenPhase.Returning }));
    }

    [Theory]
    [InlineData(WardenResponseReason.None)]
    [InlineData(WardenResponseReason.NoFire)]
    public void AnEmptyStationWarnsBeforeAnAlarmWithoutHidingActiveWork(WardenResponseReason reason)
    {
        var empty = Ready with { Reason = reason, WaterAvailable = false };
        string Status(WardenStationViewState state) => WardenStationPresentation.StatusKey(state);
        Assert.Equal("Wildfire.Warden.NoWater", Status(empty));
        Assert.Equal("Wildfire.Warden.OffDuty", Status(empty with { OffDuty = true }));
        Assert.Equal("Wildfire.Warden.Restocking", Status(empty with { Restocking = true }));
        Assert.Equal("Wildfire.Warden.Fetching", Status(empty with { Phase = WardenPhase.Fetching }));
        Assert.Equal("Wildfire.Warden.UnsafeRoute", Status(empty with { Reason = WardenResponseReason.UnsafeRoute }));
    }

    [Fact]
    public void ShiftEndRetiresTheWatchMessageWithoutHidingWorkInProgress()
    {
        var night = Ready with { OffDuty = true, Reason = WardenResponseReason.NoFire };
        string Status(WardenStationViewState state) => WardenStationPresentation.StatusKey(state);
        Assert.Equal("Wildfire.Warden.OffDuty", Status(night));
        Assert.Equal("Wildfire.Warden.OffDuty", Status(night with { Reason = WardenResponseReason.None }));
        Assert.Equal("Wildfire.Warden.NoFire", Status(night with { OffDuty = false }));
        Assert.Equal("Wildfire.Warden.NoWorker", Status(night with { AssignedWorkers = 0 }));
        Assert.Equal("Wildfire.Warden.Restocking", Status(night with { Restocking = true }));
        Assert.Equal("Wildfire.Warden.Approaching", Status(night with { Phase = WardenPhase.Approaching }));
        Assert.Equal("Wildfire.Warden.Returning", Status(night with { Phase = WardenPhase.Returning }));
    }

    [Fact]
    public void ACompletedRefillClearsTheLastWaterShortageEvenAfterTheShiftEnds()
    {
        var waiting = Ready with { Reason = WardenResponseReason.NoWater, WaterAvailable = false };
        Assert.Equal("Wildfire.Warden.NoWater", WardenStationPresentation.StatusKey(waiting));
        var supplied = waiting with { WaterAvailable = true };
        Assert.Equal("Wildfire.Warden.WaterAvailable", WardenStationPresentation.StatusKey(supplied));
        Assert.Equal("Wildfire.Warden.Restocking", WardenStationPresentation.StatusKey(supplied with { Restocking = true }));
        Assert.Equal("Wildfire.Warden.Paused", WardenStationPresentation.StatusKey(supplied with { Operational = false }));
    }

    [Fact]
    public void ASecondFireCanAppearWhileTheWardenIsMakingADelivery()
    {
        var job = Ready with { Restocking = true, Reason = WardenResponseReason.NoFire };
        Assert.Equal("Wildfire.Warden.Restocking", WardenStationPresentation.StatusKey(job, false));
        Assert.Equal("Wildfire.Warden.RestockingDuringFire", WardenStationPresentation.StatusKey(job, true));
        var foam = job with { FetchingFoam = true };
        Assert.Equal("Wildfire.Warden.FetchingFoam", WardenStationPresentation.StatusKey(foam, false));
        Assert.Equal("Wildfire.Warden.FoamDuringFire", WardenStationPresentation.StatusKey(foam, true));
        Assert.Equal("Wildfire.Warden.NoWorker", WardenStationPresentation.StatusKey(job with { AssignedWorkers = 0 }, true));
        Assert.Equal("Wildfire.Warden.Returning", WardenStationPresentation.StatusKey(job with { Phase = WardenPhase.Returning }, true));
        Assert.Equal("Wildfire.Warden.Approaching", WardenStationPresentation.StatusKey(job with { Phase = WardenPhase.Approaching }, true));
        Assert.Equal("Wildfire.Warden.Paused", WardenStationPresentation.StatusKey(job with { Operational = false }, true));
        Assert.Equal("Wildfire.Resources.Recovery", WardenStationPresentation.StatusKey(job with { UnsafeResourceState = true }, true));
    }

    [Fact]
    public void RecoveryInstructionOverridesPausedUnstaffedOrReturningStatus()
    {
        var state = Ready with { UnsafeResourceState = true, Operational = false, AssignedWorkers = 0,
            Phase = WardenPhase.Returning, Reason = WardenResponseReason.UnsafeRoute };
        Assert.Equal("Wildfire.Resources.Recovery", WardenStationPresentation.StatusKey(state));
    }

    [Fact]
    public void DisablingNewResponsesDoesNotHideAnActiveReturn()
    {
        Assert.Equal("Wildfire.Warden.Returning", WardenStationPresentation.StatusKey(
            Ready with { Operational = false, ResponseEnabled = false, Phase = WardenPhase.Returning }));
        Assert.Equal("Wildfire.Warden.ReturnDetour", WardenStationPresentation.StatusKey(
            Ready with { Operational = false, ResponseEnabled = false, Phase = WardenPhase.Returning, Detouring = true }));
        Assert.Equal("Wildfire.Warden.ApproachDetour", WardenStationPresentation.StatusKey(
            Ready with { Phase = WardenPhase.Approaching, Detouring = true }));
        Assert.Equal("Wildfire.Warden.Disabled", WardenStationPresentation.StatusKey(
            Ready with { ResponseEnabled = false }));
    }

    [Fact]
    public void FireClosureExplainsAnEmptyPostUntilTheStationReopens()
    {
        var vacant = Ready with { AssignedWorkers = 0 };
        var hot = vacant with { Hot = true, Operational = false };
        Assert.Equal("Wildfire.Warden.Hot", WardenStationPresentation.StatusKey(hot));
        Assert.Equal("Wildfire.Warden.Hot", WardenStationPresentation.StatusKey(hot with { Damaged = true }));
        Assert.Equal("Wildfire.Warden.Damaged", WardenStationPresentation.StatusKey(hot with { Hot = false, Damaged = true }));
        Assert.Equal("Wildfire.Warden.NoWorker", WardenStationPresentation.StatusKey(vacant));
    }

    [Fact]
    public void NoWorkerDoesNotShowThePreviousWorkersResponse()
    {
        Assert.Equal("Wildfire.Warden.NoWorker", WardenStationPresentation.StatusKey(
            Ready with { AssignedWorkers = 0, Reason = WardenResponseReason.Applied }));
    }

    [Fact]
    public void PendingAndCommittedWaterHaveDistinctPlayerMessages()
    {
        Assert.Equal("Wildfire.Warden.Applying", WardenStationPresentation.StatusKey(
            Ready with { Phase = WardenPhase.AwaitingApplication }));
        Assert.Equal("Wildfire.Warden.Applied", WardenStationPresentation.ReasonKey(WardenResponseReason.Applied, "Ready"));
        Assert.Equal("Wildfire.Warden.Complete", WardenStationPresentation.StatusKey(
            Ready with { Reason = WardenResponseReason.Complete }));
    }

    [Fact]
    public void WaitingToReachTheStationIsDistinctFromTheRouteToTheFire()
    {
        var waiting = Ready with { EntryBlocked = true, Reason = WardenResponseReason.NoSafeFire };
        Assert.Equal("Wildfire.Warden.NoEntry", WardenStationPresentation.StatusKey(waiting, true));
        Assert.Equal("Wildfire.Warden.NoSafeFire", WardenStationPresentation.StatusKey(
            waiting with { EntryBlocked = false }, true));
        Assert.Equal("Wildfire.Warden.OffDuty", WardenStationPresentation.StatusKey(waiting with { OffDuty = true }));
        Assert.Equal("Wildfire.Warden.Fetching", WardenStationPresentation.StatusKey(
            waiting with { Phase = WardenPhase.Fetching }));
        Assert.Equal("Wildfire.Warden.Restocking", WardenStationPresentation.StatusKey(waiting with { Restocking = true }));
    }

    [Fact]
    public void UnsafeWaterOnlyExplainsAnEmptyStationWaitingForASafeRefill()
    {
        var blocked = Ready with
        {
            Reason = WardenResponseReason.NoWater, WaterAvailable = false, WaterRouteBlocked = true
        };
        Assert.Equal("Wildfire.Warden.UnsafeWater", WardenStationPresentation.StatusKey(blocked));
        Assert.Equal("Wildfire.Warden.UnsafeWater", WardenStationPresentation.StatusKey(
            blocked with { Reason = WardenResponseReason.NoFire }, fireInRange: true));
        Assert.Equal("Wildfire.Warden.NoWater", WardenStationPresentation.StatusKey(
            blocked with { WaterRouteBlocked = false }));
        Assert.Equal("Wildfire.Warden.WaterAvailable", WardenStationPresentation.StatusKey(
            blocked with { WaterAvailable = true }));
        Assert.Equal("Wildfire.Warden.Restocking", WardenStationPresentation.StatusKey(
            blocked with { Restocking = true }));
        Assert.Equal("Wildfire.Warden.OffDuty", WardenStationPresentation.StatusKey(
            blocked with { OffDuty = true }));
        Assert.Equal("Wildfire.Warden.NoSafeFire", WardenStationPresentation.StatusKey(
            blocked with { Reason = WardenResponseReason.NoSafeFire }));
    }

    [Fact]
    public void RestockingExplainsNativeCarryWorkInsteadOfStaleTargetFailure()
    {
        Assert.Equal("Wildfire.Warden.Restocking", WardenStationPresentation.StatusKey(
            Ready with { Restocking = true, Reason = WardenResponseReason.NoSafeFire }));
    }

    [Fact]
    public void ThrowingOrReentrantNotificationCannotRepeatOrClearUnsafeResourceState()
    {
        var transaction = new NativeResourceTransaction();
        var notice = new NativeResourceRecoveryNotice();
        var inventoryError = new InvalidOperationException("native event after mutation");
        Assert.Same(inventoryError, Assert.Throws<InvalidOperationException>(() =>
            transaction.TransferInventory(() => throw inventoryError)));
        int attempts = 0;
        Assert.Throws<InvalidOperationException>(() => notice.ShowIfNeeded(transaction.IsIndeterminate, () =>
        {
            attempts++;
            notice.ShowIfNeeded(transaction.IsIndeterminate, () => attempts++);
            throw new InvalidOperationException("notification subscriber failed");
        }));
        notice.ShowIfNeeded(transaction.IsIndeterminate, () => attempts++);
        Assert.Equal(1, attempts);
        Assert.True(transaction.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(transaction.ThrowIfSaveUnsafe);
    }

    [Fact]
    public void OnlyWorldLoadRearmsTheRecoveryNotice()
    {
        var notice = new NativeResourceRecoveryNotice();
        int attempts = 0;
        notice.ShowIfNeeded(false, () => attempts++);
        notice.ShowIfNeeded(true, () => attempts++);
        notice.ShowIfNeeded(false, () => attempts++);
        notice.ShowIfNeeded(true, () => attempts++);
        Assert.Equal(1, attempts);
        notice.ResetForWorldLoad();
        notice.ShowIfNeeded(true, () => attempts++);
        Assert.Equal(2, attempts);
    }
}
