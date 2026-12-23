using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeSmokeRestoreTests
{
    private static void Reload(NativeSmokeDeliveryFixture source, NativeSmokeDeliveryFixture destination)
    {
        object Unused(string name) => Proxy(name, (method, _) => throw new InvalidOperationException(method.Name));
        var residents = destination.CreateResidents(Unused("Beavers.ITimberbornBeaverPositionProvider"),
            Unused("Visuals.ITimberbornGpuVisualFieldSurface"), Unused("Runtime.ITimberbornFireLogSink"));
        Call(residents, "RestoreSmoke", Call(source.Dispatcher, "CaptureState"));
    }

    [Theory]
    [InlineData(1, .6f)]
    [InlineData(8, .3f)]
    public void SavedSmokeIsActiveBeforeFirstDispatchWithoutChangingDoseOrCooldown(int samples, float speed)
    {
        var before = new NativeSmokeDeliveryFixture();
        before.Add(A, worker: true);
        for (uint tick = 3; tick <= 3 * samples; tick += 3) before.Dispatch(tick, true, A);
        var after = new NativeSmokeDeliveryFixture();
        after.Add(A, worker: true);
        after.AddSpeed(A, .2f);
        Reload(before, after);
        Assert.Equal(speed, after.Speed(A), 5);
        Assert.Equal(samples == 1, after.Active(A));
        Assert.Equal(before.History(), after.History());
        after.Dispatch((uint)(3 * samples + 1), true, A);
        Assert.Equal(before.History(), after.History());
        Assert.Equal(speed, after.Speed(A), 5);
        after.Dispatch((uint)(3 * samples + 2), false, A);
        Assert.Equal(1.2f, after.Speed(A), 5);
        Assert.False(after.Active(A));
    }

    [Fact]
    public void RecoveredAndMissingResidentsDoNotGetNewEffects()
    {
        var before = new NativeSmokeDeliveryFixture();
        before.Add(A); before.Add(B);
        before.Dispatch(1, true, A, B);
        before.Dispatch(4, true, A, B);
        before.Dispatch(5, false, A);
        var after = new NativeSmokeDeliveryFixture();
        after.Add(A, worker: true);
        Reload(before, after);
        Assert.Equal(1f, after.Speed(A));
        Assert.False(after.Active(A));
        Assert.Equal(before.History(), after.History());
    }

    [Fact]
    public void BodyAwaitingRemovalNeverReacquiresSmokeEffectsOnLoad()
    {
        var before = new NativeSmokeDeliveryFixture();
        before.Add(A); before.Add(B);
        before.Dispatch(1, true, A, B);
        var after = new NativeSmokeDeliveryFixture();
        after.Add(A, worker: true); after.Add(B, worker: true);
        Set(after.Characters[A], "<Alive>k__BackingField", false);
        after.OnToggle(A, () => throw new Exception("Touched a dead resident's status"));
        Reload(before, after);
        Assert.False(after.Active(A));
        Assert.Equal(1f, after.Speed(A));
        Assert.True(after.Active(B));
        Assert.Equal(.5f, after.Speed(B));
        Assert.Equal(before.History(), after.History());
    }

    [Fact]
    public void FailedRestorationReleasesPriorBonusesOnTeardown()
    {
        var before = new NativeSmokeDeliveryFixture();
        before.Add(A); before.Add(B);
        before.Dispatch(1, true, A, B);
        var after = new NativeSmokeDeliveryFixture();
        after.Add(A, worker: true); after.Add(B, worker: true);
        after.OnToggle(B, () => throw new InvalidOperationException("late subscriber"));
        var error = Assert.Throws<TargetInvocationException>(() => Reload(before, after));
        Assert.Equal("late subscriber", error.GetBaseException().Message);
        Assert.Equal(.5f, after.Speed(A));
        Call(after.Dispatcher, "Clear");
        Assert.Equal(1f, after.Speed(A));
        Assert.False(after.Active(A)); Assert.False(after.Active(B));
    }
}
