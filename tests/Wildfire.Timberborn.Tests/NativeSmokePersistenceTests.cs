using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeSmokePersistenceTests
{
    [Fact]
    public void ClampedWorkersKeepDistinctPenaltiesAcrossTwoRestarts()
    {
        var live = Workers();
        live.AddSpeed(B, .2f);
        for (uint tick = 3; tick <= 24; tick += 3) live.Dispatch(tick, true, B, A);
        live.AddSpeed(A, -.4f);
        live.AddSpeed(B, -.6f);
        Assert.Equal(.05f, live.Speed(A));
        Assert.Equal(.05f, live.Speed(B));

        var once = Workers();
        once.AddSpeed(A, -.4f);
        once.AddSpeed(B, -.4f);
        once.RestoreFrom(live);
        var twice = Workers();
        twice.AddSpeed(A, -.4f);
        twice.AddSpeed(B, -.4f);
        twice.RestoreFrom(once);

        foreach (var worker in new[] { live, once, twice })
        {
            Assert.Equal(.05f, worker.Speed(A));
            Assert.Equal(.05f, worker.Speed(B));
            worker.AddSpeed(A, .5f);
            worker.AddSpeed(B, .5f);
            Assert.Equal(.35f, worker.Speed(A), 5);
            Assert.Equal(.2f, worker.Speed(B), 5);
            worker.Dispatch(25, false, A, B);
            Assert.Equal(1.1f, worker.Speed(A), 5);
            Assert.Equal(1.1f, worker.Speed(B), 5);
            Assert.Null(Baselines(SavedEffects(worker.CreateResidents())));
        }
    }

    [Fact]
    public void PreparationAndCleanupPreservePendingPenaltiesUntilWorldReset()
    {
        var live = Workers();
        live.Dispatch(3, true, B, A);
        var session = live.CreateResidents();
        const string contact = "3/00000000000000000000000000000001/2";
        Call(GetField(session, "_flameContacts")!, "Restore", contact);
        var source = SavedEffects(session);
        string? original = Baselines(source);
        Assert.NotNull(original);
        var next = Workers(status: false);
        var residents = next.CreateResidents();
        Call(residents, "LoadEffects", source);
        Call(residents, "ClearSmoke");
        Assert.Equal(contact, Call(GetField(residents, "_flameContacts")!, "Encode"));
        Assert.Equal(original, Baselines(SavedEffects(residents, ready: false)));
        Call(residents, "RestoreSmoke", live.RoundTripSmoke());
        Call(residents, "ClearSmoke");
        Assert.Equal(1f, next.Speed(A));
        Assert.Equal(original, Baselines(SavedEffects(residents, ready: false)));
        Call(residents, "ResetEffects");
        Assert.Null(Call(GetField(residents, "_flameContacts")!, "Encode"));
        Assert.Null(Baselines(SavedEffects(residents, ready: false)));
    }

    [Fact]
    public void AFailedRestoreReleasesOnlyItsSavedPenalty()
    {
        var live = Workers();
        live.AddSpeed(A, .2f);
        live.Dispatch(3, true, A);
        live.AddSpeed(A, -.2f);
        var next = Workers();
        var cause = new InvalidOperationException("after restoring the original contribution");
        next.OnBonus(A, () => throw cause);
        var error = Assert.Throws<TargetInvocationException>(() => next.RestoreFrom(live));
        Assert.Same(cause, error.GetBaseException());
        Assert.Equal(.4f, next.Speed(A), 5);
        Call(next.Dispatcher, "Clear");
        Assert.Equal(1f, next.Speed(A), 5);
        Assert.False(next.Active(A));
    }

    [Fact]
    public void AStatusOnlyResidentUsesTheNewWorkerWhenOneBecomesAvailable()
    {
        var live = new NativeSmokeDeliveryFixture();
        live.Add(A);
        live.Add(B, worker: true);
        live.Dispatch(3, true, A, B);

        var next = Workers();
        next.AddSpeed(A, .2f);
        next.AddSpeed(B, .2f);
        next.RestoreFrom(live);
        Assert.Equal(.6f, next.Speed(A), 5);
        Assert.Equal(.7f, next.Speed(B), 5);
        next.Dispatch(4, false, A, B);
        Assert.Equal(1.2f, next.Speed(A), 5);
        Assert.Equal(1.2f, next.Speed(B), 5);
    }

    [Theory]
    [InlineData(A + ":1/" + A + ":1")]
    [InlineData(A + ":1/" + B + ":1")]
    [InlineData(A + ":NaN")]
    [InlineData(A + ":Infinity")]
    [InlineData(A + ":-1")]
    [InlineData(A + ":0")]
    [InlineData(A + ":1001")]
    [InlineData("")]
    public void DamagedOrUnmatchedDataFailsBeforeStatusOrBonusWrites(string invalid)
    {
        var live = Workers();
        live.Dispatch(3, true, A);
        var next = Workers();
        var residents = next.CreateResidents();
        Set(residents, "_savedBaselines", invalid);
        var error = Assert.Throws<TargetInvocationException>(() => Call(residents, "RestoreSmoke", live.RoundTripSmoke()));
        Assert.IsType<FormatException>(error.GetBaseException());
        Assert.False(next.Active(A));
        Assert.Equal(1f, next.Speed(A));
        Assert.Equal(invalid, Baselines(SavedEffects(residents, ready: false)));
    }

    private static NativeSmokeDeliveryFixture Workers(bool status = true)
    {
        var fixture = new NativeSmokeDeliveryFixture();
        fixture.Add(A, status, worker: true);
        fixture.Add(B, status, worker: true);
        return fixture;
    }

    private static string? Baselines(object loader)
    {
        var residents = new NativeSmokeDeliveryFixture().CreateResidents();
        Call(residents, "LoadEffects", loader);
        return (string?)GetField(residents, "_savedBaselines");
    }
}
