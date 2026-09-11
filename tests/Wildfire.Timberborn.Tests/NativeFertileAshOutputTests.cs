using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeFertileAshOutputTests
{
    [Fact]
    public void FinishedGathererAcceptsFiniteAshWithoutNativePlantYieldAndSuppliesFertilizer()
    {
        using var f = new NativeFertilizerSatchelFixture();
        var (output, inventory) = f.CreateAshOutput();
        Assert.Equal("Wildfire.FertileAshOutput", f.Get(inventory, "ComponentName"));
        Assert.Equal(false, f.Get(inventory, "Enabled"));
        f.Call(output, "OnEnterFinishedState");
        Assert.Equal(true, f.Get(inventory, "Enabled"));
        Assert.Equal(true, f.Get(inventory, "PublicOutput"));
        Assert.Equal(false, f.Get(inventory, "PublicInput"));
        Assert.Equal(20, f.Call(inventory, "LimitedAmount", "FertileAsh"));
        Assert.Equal(20, f.Call(inventory, "UnreservedCapacity", "FertileAsh"));
        f.Give(inventory, 20);
        Assert.Equal(0, f.Call(inventory, "UnreservedCapacity", "FertileAsh"));
        f.Transfer(() => Assert.True(f.Move(inventory, f.Inventory)));
        Assert.Equal(19, f.Quantity(inventory));
        Assert.Equal(1, f.Quantity(f.Inventory));
        Assert.Equal(1, f.Call(inventory, "UnreservedCapacity", "FertileAsh"));
        f.Call(output, "OnExitFinishedState");
        Assert.Equal(false, f.Get(inventory, "Enabled"));
        Assert.Throws<TargetInvocationException>(() => f.Call(output, "InitializeInventory", f.Source));
    }
}
