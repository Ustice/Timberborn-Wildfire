using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeFertileAshOutputTests
{
    [Fact]
    public void WorkplaceSupplyOnlyCountsFreeUnitsInEnabledPublicStorage()
    {
        using var f = new NativeFertilizerSatchelFixture();
        var (output, inventory) = f.CreateAshOutput();
        var gate = Activator.CreateInstance(f.T("Timberborn.BlockingSystem", "BlockableObject"))!;
        f.AttachCache(inventory, gate, Activator.CreateInstance(f.T("Timberborn.InventorySystem", "Inventories"))!);
        var read = f.Mod("FertilizerSatchelStock").GetMethod("Supply", BindingFlags.NonPublic | BindingFlags.Static)!;
        (int Available, bool Blocked) Supply(object source) => ((int, bool))read.Invoke(null, [source])!;

        f.Call(output, "OnEnterFinishedState");
        Assert.Equal((0, false), Supply(inventory));
        f.Call(inventory, "GiveExistingIgnoringCapacity", f.Amount("ContaminatedAsh"));
        Assert.Equal((0, false), Supply(inventory));
        Assert.Equal(19, f.Call(inventory, "UnreservedCapacity", "FertileAsh"));
        f.Give(inventory, 2);
        Assert.Equal((2, false), Supply(inventory));
        f.Call(inventory, "ReserveStock", f.Amount());
        Assert.Equal((1, false), Supply(inventory));
        var fire = new object();
        f.Call(gate, "Block", fire);
        Assert.Equal((0, true), Supply(inventory));
        Assert.Equal(1, f.Call(inventory, "UnreservedAmountInStock", "FertileAsh"));
        f.Call(gate, "Unblock", fire);
        Assert.Equal((1, false), Supply(inventory));
        f.Transfer(() => Assert.True(f.Move(inventory, f.Inventory)));
        Assert.Equal((0, false), Supply(f.Inventory));
        Assert.Equal((0, false), Supply(inventory));
        f.Call(gate, "Block", fire);
        Assert.Equal((0, false), Supply(inventory));
        f.Call(gate, "Unblock", fire);
        f.Call(inventory, "UnreserveStock", f.Amount());
        Assert.Equal((1, false), Supply(inventory));
        f.Call(output, "OnExitFinishedState");
        Assert.Equal((0, false), Supply(inventory));
        Assert.Equal(1, f.Quantity(inventory));
    }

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
