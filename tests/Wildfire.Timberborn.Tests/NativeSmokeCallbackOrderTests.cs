using System.Collections;
using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeSmokeCallbackOrderTests
{
    [Fact]
    public void StatusCallbackChangesTheBaselineBeforeSmokeApplies()
    {
        var f = new NativeSmokeDeliveryFixture(); f.Add(A, worker: true);
        f.OnToggle(A, () => f.AddSpeed(A, -.8f));
        f.Dispatch(1, true, A);
        Assert.Equal(.1f, f.Speed(A), 5);
        Assert.Single(f.History());
    }

    [Fact]
    public void NativeWorkerTickReadsThePenaltyUntilRecoveryWithoutCompounding()
    {
        var f = new NativeSmokeDeliveryFixture(); f.Add(A, status: false, worker: true);
        f.AddSpeed(A, .2f);
        f.Dispatch(1, true, A);
        f.Dispatch(5, true, A);
        Assert.Equal(.6f, f.Speed(A), 5);
        // The real Worker.Tick writes the property before its absent Unity animator fails.
        var error = Assert.Throws<TargetInvocationException>(() => Call(f.Workers[A], "Tick"));
        Assert.IsType<NullReferenceException>(error.GetBaseException());
        Assert.Equal(.6f, (float)Get(f.Workers[A], "WorkingSpeedMultiplier")!, 5);
        f.AddSpeed(A, .2f);
        f.Dispatch(9, false, A);
        Assert.Equal(1.4f, f.Speed(A), 5);
    }

    [Fact]
    public void ActorRemovedByStatusCallbackCannotReceiveStaleWorkerWrite()
    {
        var f = new NativeSmokeDeliveryFixture(); f.Add(A, worker: true);
        f.OnToggle(A, () => ((IDictionary)GetField(f.Registry, "_entities")!).Remove(Guid.Parse(A)));
        var error = Assert.Throws<TargetInvocationException>(() => f.Dispatch(1, true, A));
        Assert.Equal("Wildfire.Timberborn.Beavers.TimberbornBeaverFieldDeliveryException", error.InnerException!.GetType().FullName);
        Assert.True(f.Active(A)); Assert.Equal(1f, f.Speed(A)); Assert.Empty(f.History());
        // Supplied registry removal, not Unity GameObject destruction or full native death lifecycle.
    }

    [Theory]
    [InlineData(.2f)]
    [InlineData(-.4f)]
    public void RecoveryRemovesOnlySmokeEvenWhenAnotherBonusChangesDuringTheCallback(float delta)
    {
        var f = new NativeSmokeDeliveryFixture(); f.Add(A, worker: true);
        f.Dispatch(1, true, A);
        Assert.Equal(.5f, f.Speed(A));
        f.OnToggle(A, () => f.AddSpeed(A, delta));
        f.Dispatch(2, false, A);
        Assert.Equal(1f + delta, f.Speed(A), 5);
        Assert.False(f.Active(A));
        Assert.Empty((IDictionary)GetField(f.Adapter, "_penalties")!);
    }

    [Fact]
    public void RepeatedSmokeOnlyChangesBonusAtOnsetEscalationAndRelease()
    {
        var f = new NativeSmokeDeliveryFixture(); f.Add(A, status: false, worker: true);
        int changes = 0;
        f.OnBonus(A, () => changes++);
        for (uint tick = 1; tick < 42; tick += 4) f.Dispatch(tick, true, A);
        Assert.Equal(.25f, f.Speed(A));
        Assert.Equal(2, changes);
        Call(f.Adapter, "Clear");
        Assert.Equal(1f, f.Speed(A));
        Assert.Equal(3, changes);
        Call(f.Adapter, "Clear");
        Assert.Equal(3, changes);
    }

    [Fact]
    public void RestoredHistoryCannotRemoveASeparatePenalty()
    {
        var f = new NativeSmokeDeliveryFixture(); f.Add(A, worker: true);
        f.AddSpeed(A, -.7f);
        Call(f.Adapter, "RecoverSmokeReaction", A);
        Assert.Equal(.3f, f.Speed(A), 5);
    }
}
