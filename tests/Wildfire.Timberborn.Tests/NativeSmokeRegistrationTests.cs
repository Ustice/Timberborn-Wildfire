using System.Collections;
using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeSmokeRegistrationTests
{
    [Fact]
    public void FirstCoughRegistersOnceAndReadsSpeedAfterTheLastListener()
    {
        var f = new NativeSmokeDeliveryFixture();
        var subject = Subject();
        f.Add(A, worker: true, statusSubject: subject);
        int notifications = 0;
        Subscribe(subject, "StatusToggled", () =>
        {
            if (++notifications == 3) f.AddSpeed(A, .2f);
        });

        for (uint tick = 3; tick <= 21; tick += 3) f.Dispatch(tick, true, A);
        Assert.Equal(3, notifications);
        Assert.Equal(.6f, f.Speed(A), 5);
        f.Dispatch(24, true, A);
        Assert.Equal(5, notifications);
        Assert.Equal(.3f, f.Speed(A), 5);
        f.Dispatch(25, false, A);
        Assert.Equal(6, notifications);
        Assert.Equal(1.2f, f.Speed(A), 5);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RegistrationAndActivationEachStopWhenTheirListenerLosesTheResident(int lostAt)
    {
        var f = new NativeSmokeDeliveryFixture();
        var subject = Subject();
        f.Add(A, worker: true, statusSubject: subject);
        int notifications = 0;
        Subscribe(subject, "StatusToggled", () =>
        {
            if (++notifications == lostAt) Set(f.Characters[A], "<Alive>k__BackingField", false);
        });

        var error = Assert.Throws<TargetInvocationException>(() => f.Dispatch(1, true, A));

        Assert.Equal(M("Beavers.TimberbornBeaverFieldDeliveryException"), error.InnerException!.GetType());
        Assert.Equal(lostAt, notifications);
        Assert.Equal(1f, f.Speed(A));
        Assert.Empty(f.History());
    }

    // Use the installed StatusSubject and its real registration events. A
    // cached placeholder icon keeps sprite loading and resizing out of Unity.
    private static object Subject()
    {
        static Type Status(string name) => T("Timberborn.StatusSystem", name);
        var assets = NativePersistenceProxy.Create(T("Timberborn.AssetSystem", "IAssetLoader"), (_, _) => null);
        var sprites = Activator.CreateInstance(Status("StatusSpriteLoader"), assets)!;
        var resizer = Activator.CreateInstance(T("Timberborn.SpriteOperations", "SpriteResizer"), [null])!;
        var map = (IDictionary)GetField(resizer, "_spritesMap")!;
        var key = map.GetType().GetGenericArguments()[0];
        map.Add(Activator.CreateInstance(key, null, 32)!, null);
        var clock = NativePersistenceProxy.Create(T("Timberborn.TimeSystem", "IDayNightCycle"), (_, _) => 0f);
        var factory = Activator.CreateInstance(Status("StatusInstanceFactory"), clock, resizer, sprites)!;
        var aggregator = Activator.CreateInstance(Status("StatusAggregator"), [null])!;
        return Activator.CreateInstance(Status("StatusSubject"), Flags, null, [factory, null, aggregator, null], null)!;
    }
}
