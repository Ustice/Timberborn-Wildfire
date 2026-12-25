using System.Globalization;
using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

// Begin with the IDs copied out of the settled field. No Unity scene or GPU is required.
public sealed class NativeFlameDeliveryTests
{
    private static readonly List<Guid> Pair = [Guid.Parse(A), Guid.Parse(B)];

    [Fact]
    public void NativeWetFurDelaysInjuryAcrossTheStepThreeCheckpoint()
    {
        using var dry = NativeInjuryFixture.ForResident();
        using var wet = NativeInjuryFixture.ForResident();
        wet.Apply(.75f, "WetFur");
        var colony = Colony(dry, wet);
        var first = colony.CreateResidents();
        Call(Flames(first), "Advance", 3u, Pair);
        var saved = SavedEffects(first);
        var resumed = colony.CreateResidents();
        Call(resumed, "LoadEffects", saved);
        var flames = Flames(resumed);
        Assert.Equal($"3/{Pair[0]:N}/3/{Pair[1]:N}/2", Call(flames, "Encode"));
        Call(flames, "Advance", 4u, Pair);
        Assert.Equal(-.25f, dry.Points);
        Assert.Equal(0f, wet.Points);
        Call(flames, "Advance", 5u, Pair);
        Assert.Equal(-.25f, wet.Points);
        Assert.Equal(-.25f, dry.Points);
        Assert.Null(Call(flames, "Encode"));
    }

    [Fact]
    public void DisabledWetFurDoesNotProtectAndDeadResidentsLoseTheirDose()
    {
        using var first = NativeInjuryFixture.ForResident();
        using var next = NativeInjuryFixture.ForResident();
        first.Apply(.75f, "WetFur");
        NativeInjuryFixture.Call(first.Manager, "DisableNeed", "WetFur");
        Assert.Equal(.75f, NativeInjuryFixture.Call(first.Manager, "GetNeedPoints", "WetFur"));
        var colony = Colony(first, next);
        var flames = Flames(colony.CreateResidents());
        Call(flames, "Advance", 3u, Pair);
        Set(colony.Characters[B], "<Alive>k__BackingField", false);
        Call(flames, "Advance", 4u, Pair);
        Assert.Equal(-.25f, first.Points);
        Assert.Equal(0f, next.Points);
        Assert.Null(Call(flames, "Encode"));
    }

    [Fact]
    public void FirstCallbackCanInjureTheNextResidentBeforeDelivery()
    {
        using var first = NativeInjuryFixture.ForResident();
        using var next = NativeInjuryFixture.ForResident();
        first.On("NeedChangedCriticalState", () => next.Apply(-.125f));
        var flames = Flames(Colony(first, next).CreateResidents());
        Call(flames, "Advance", 3u, Pair);
        Call(flames, "Advance", 4u, Pair);
        Assert.Equal(-.25f, first.Points);
        Assert.Equal(-.125f, next.Points);
        Assert.Null(Call(flames, "Encode"));
    }

    [Fact]
    public void ThrowingNativeCallbackStillBlocksTheBatchAfterTheWrite()
    {
        using var first = NativeInjuryFixture.ForResident();
        using var next = NativeInjuryFixture.ForResident();
        first.On("NeedChangedCriticalState", () => throw new InvalidOperationException("subscriber"));
        var flames = Flames(Colony(first, next).CreateResidents());
        Call(flames, "Advance", 3u, Pair);
        var error = Assert.Throws<TargetInvocationException>(() => Call(flames, "Advance", 4u, Pair));
        Assert.Equal("TimberbornBeaverFieldDeliveryException", error.InnerException!.GetType().Name);
        Assert.Contains(A, error.InnerException.Message);
        Assert.Equal("subscriber", error.InnerException.InnerException!.Message);
        Assert.Equal(-.25f, first.Points);
        Assert.Equal(0f, next.Points);
    }

    [Fact]
    public void FailedContactAndInjuryLoggingCannotCancelNativeEffects()
    {
        using var first = NativeInjuryFixture.ForResident();
        using var next = NativeInjuryFixture.ForResident();
        var colony = Colony(first, next);
        var messages = new List<string>();
        colony.OnLog = message =>
        {
            messages.Add(message);
            throw new InvalidOperationException("log offline");
        };
        var flames = Flames(colony.CreateResidents());
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = culture;
            Call(flames, "Advance", 3u, Pair);
            Call(flames, "Advance", 4u, Pair);
        }
        finally { CultureInfo.CurrentCulture = previous; }
        Assert.Equal(-.25f, first.Points);
        Assert.Equal(-.25f, next.Points);
        Assert.Null(Call(flames, "Encode"));
        if (flames.GetType().GetMethod("TraceContact", Flags) is null)
            Assert.Empty(messages);
        else
        {
            Assert.Contains($"wildfire_flame_contact tick=3 id={A} wet=False", messages);
            Assert.Contains($"wildfire_flame_injury tick=4 id={B} points=-0.25", messages);
        }
    }

    private static object Flames(object residents) => GetField(residents, "_flameContacts")!;
    private static NativeSmokeDeliveryFixture Colony(NativeInjuryFixture first, NativeInjuryFixture next)
    {
        var colony = new NativeSmokeDeliveryFixture();
        colony.Add(A, status: false, needs: first.Manager);
        colony.Add(B, status: false, needs: next.Manager);
        return colony;
    }
}
