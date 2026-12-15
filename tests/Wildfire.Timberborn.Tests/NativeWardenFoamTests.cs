using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeWardenFoamTests
{
    [Fact]
    public void NozzleUsesOneCartridgeAndKeepsTheRealTankUntilTheSecondShot()
    {
        using var f = new NativeWardenReturnFixture();
        f.Give(f.Source);
        f.Call(f.Destination, "GiveExistingIgnoringCapacity", f.Amount("WildfireFoam", 2));
        void Prime() => f.Transfer(() => f.Call(f.Equipment, "PrimeSprayer", f.Destination));
        Prime();
        Prime();
        Assert.Equal(1, f.Call(f.Destination, "AmountInStock", "WildfireFoam"));
        Assert.True((bool)f.Get(f.Equipment, "Primed")!);
        f.Call(f.Equipment, "Discharge", true);
        Assert.Equal(1, f.Quantity(f.Source));
        Assert.False((bool)f.Get(f.Equipment, "Primed")!);
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(
            () => f.Call(f.Equipment, "Discharge", true)).InnerException);
        f.Call(f.Equipment, "Discharge", false);
        Assert.Equal(0, f.Quantity(f.Source));
        Assert.Equal(1, f.Call(f.Destination, "AmountInStock", "WildfireFoam"));
    }

    [Fact]
    public void ReservedFoamCannotUpgradeAPlainWaterShot()
    {
        using var f = new NativeWardenReturnFixture();
        f.Give(f.Source);
        var cartridge = f.Amount("WildfireFoam");
        f.Call(f.Destination, "GiveExistingIgnoringCapacity", cartridge);
        f.Call(f.Destination, "ReserveStock", cartridge);
        f.Transfer(() => f.Call(f.Equipment, "PrimeSprayer", f.Destination));
        Assert.False((bool)f.Get(f.Equipment, "Primed")!);
        f.Call(f.Equipment, "Discharge", false);
        Assert.Equal(0, f.Quantity(f.Source));
        Assert.Equal(1, f.Call(f.Destination, "AmountInStock", "WildfireFoam"));
    }
}
