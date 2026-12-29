using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Tests;

public sealed class WardenSortieTests
{
    [Theory]
    [InlineData(WardenPhase.Idle, nameof(FireWalkMode.Ignore), false, false)]
    [InlineData(WardenPhase.Fetching, nameof(FireWalkMode.Outbound), true, false)]
    [InlineData(WardenPhase.Approaching, nameof(FireWalkMode.Outbound), true, false)]
    [InlineData(WardenPhase.Applying, nameof(FireWalkMode.Ignore), true, true)]
    [InlineData(WardenPhase.AwaitingApplication, nameof(FireWalkMode.Ignore), true, true)]
    [InlineData(WardenPhase.Returning, nameof(FireWalkMode.Escape), false, false)]
    [InlineData(WardenPhase.Retargeting, nameof(FireWalkMode.Ignore), false, false)]
    public void RestoredPhaseDeterminesRouteAndTargetRequirements(WardenPhase phase, string mode, bool needsTarget, bool aiming)
    {
        var sortie = new WardenSortie();
        sortie.Restore((int)phase, 0);
        Assert.Equal(mode, sortie.WalkMode().ToString());
        Assert.Equal(needsTarget, sortie.NeedsFireTarget);
        Assert.Equal(aiming, sortie.IsAiming);
    }

    [Fact]
    public void StoppedOutboundWalkDoesNotBecomeApplication()
    {
        var sortie = new WardenSortie();
        sortie.Begin(alreadyLoaded: true);
        sortie.Arrived(physicallyAtApproach: false);
        sortie.Advance(.2f);
        Assert.Equal(WardenPhase.Returning, sortie.Phase);
        Assert.False(sortie.AwaitingApplication);
    }

    [Fact]
    public void CancellationWinsOverLateWalkSuccess()
    {
        var sortie = new WardenSortie();
        sortie.Begin(alreadyLoaded: true);
        sortie.Cancel();
        sortie.Arrived(physicallyAtApproach: true);
        Assert.Equal(WardenPhase.Returning, sortie.Phase);
    }

    [Fact]
    public void ReplanningAfterRestoreCannotExtendTheReturnTimeout()
    {
        var sortie = new WardenSortie();
        sortie.Begin(alreadyLoaded: true);
        sortie.Advance(1.5f);
        sortie.Cancel();
        Assert.Equal(0, sortie.HoursInPhase);
        sortie.Advance(1.5f);
        var resumed = new WardenSortie();
        resumed.Restore((int)sortie.Phase, sortie.HoursInPhase);
        Assert.Equal(WardenWalk.PlanReturn, resumed.TakePendingWalk());
        resumed.Cancel();
        Assert.Equal(WardenWalk.Restart, resumed.TakePendingWalk());
        Assert.Equal(WardenWalk.None, resumed.TakePendingWalk());
        resumed.Advance(.5f);
        Assert.False(resumed.TimedOut);
        resumed.Advance(.1f);
        Assert.True(resumed.TimedOut);
    }

    [Fact]
    public void RestoredWardenFinishingAimStillStopsTheSavedWalkOnce()
    {
        var sortie = new WardenSortie();
        sortie.Restore((int)WardenPhase.Applying, .04f);
        sortie.Advance(.02f);
        Assert.True(sortie.AwaitingApplication);
        Assert.Equal(WardenWalk.Restart, sortie.TakePendingWalk());
        Assert.Equal(WardenWalk.None, sortie.TakePendingWalk());
    }

    [Fact]
    public void OnlyTheInterruptedTripOwnsItsReturn()
    {
        var sortie = new WardenSortie();
        sortie.Restore((int)WardenPhase.Returning, 1);
        sortie.Finish();
        Assert.Equal(WardenWalk.None, sortie.TakePendingWalk());

        // A native handoff can also replace the job without a final tick.
        sortie.Restore((int)WardenPhase.Returning, 1);
        sortie.Begin(alreadyLoaded: false);
        Assert.Equal(WardenWalk.None, sortie.TakePendingWalk());
        Assert.Equal(0, sortie.HoursInPhase);
    }

    [Fact]
    public void SavedPendingApplicationWaitsForExplicitCommit()
    {
        var original = new WardenSortie();
        original.Begin(alreadyLoaded: true);
        original.Arrived(physicallyAtApproach: true);
        original.Advance(.05f);
        var restored = new WardenSortie();
        restored.Restore((int)original.Phase, original.HoursInPhase);
        restored.Advance(.1f);
        Assert.True(restored.AwaitingApplication);
        restored.Applied();
        Assert.Equal(WardenPhase.Returning, restored.Phase);
        Assert.Equal(WardenWalk.PlanReturn, restored.TakePendingWalk());
        Assert.Throws<InvalidOperationException>(() => restored.Applied());
    }

    [Theory]
    [InlineData(WardenPhase.Applying)]
    [InlineData(WardenPhase.AwaitingApplication)]
    public void WalkingToAnotherFireInvalidatesTheOldAim(WardenPhase phase)
    {
        var sortie = new WardenSortie();
        sortie.Restore((int)phase, .04f);
        sortie.Begin(alreadyLoaded: true);
        Assert.Equal(WardenWalk.None, sortie.TakePendingWalk());
        Assert.Equal(FireWalkMode.Outbound, sortie.WalkMode());
        sortie.Advance(.1f);
        Assert.Throws<InvalidOperationException>(() => sortie.Applied());
        sortie.Arrived(true);
        sortie.Advance(.04f);
        Assert.False(sortie.AwaitingApplication);
        sortie.Advance(.02f);
        Assert.True(sortie.AwaitingApplication);
    }

    [Fact]
    public void FoamNeedsAnotherSafeArrivalAndCommitToSpendTheTank()
    {
        var sortie = new WardenSortie();
        sortie.Begin(alreadyLoaded: true);
        sortie.Arrived(true);
        sortie.Advance(.05f);
        sortie.Applied(foam: true);
        var restored = new WardenSortie();
        restored.Restore((int)sortie.Phase, sortie.HoursInPhase);
        Assert.Equal(WardenPhase.Retargeting, restored.Phase);
        Assert.Equal(WardenWalk.Restart, restored.TakePendingWalk());
        Assert.Throws<InvalidOperationException>(() => restored.Applied(foam: true));
        restored.Begin(alreadyLoaded: true);
        restored.Advance(.1f);
        Assert.False(restored.AwaitingApplication);
        restored.Arrived(true);
        restored.Advance(.05f);
        restored.Applied();
        Assert.Equal(WardenPhase.Returning, restored.Phase);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(40, 0)]
    [InlineData(1, -1)]
    [InlineData(1, float.NaN)]
    public void CorruptSavedStateIsRejected(int phase, float hours) =>
        Assert.Throws<InvalidOperationException>(() => new WardenSortie().Restore(phase, hours));
}
