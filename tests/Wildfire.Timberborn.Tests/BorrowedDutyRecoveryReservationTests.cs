using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed partial class BorrowedDutyRecoveryTests
{
    private static void ReleaseCapacity(NativeWardenReturnFixture f)
    {
        var executor = Activator.CreateInstance(f.Mod("FireBell.BorrowedDutyExecutor"), new object?[5])!;
        Set(executor, "_reserver", f.Reserver);
        Set(executor, "_returnInventory", f.Destination);
        f.Transfer(() => f.Call(executor, "ReleaseReturnReservation"));
        f.Call(f.Resources, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void OwnCapacityCleanupDoesNotLoseIdentityWhenForeignStockReservationAppears()
    {
        using var f = new NativeWardenReturnFixture();
        f.Give(f.Source);
        f.Call(f.Reserver, "ReserveCapacity", f.Destination, f.Amount());
        f.Call(f.Reserver, "ReserveExactStockAmount", f.Source, f.Amount());

        Assert.False(f.Exact());
        ReleaseCapacity(f);

        Assert.Null(f.Get(f.Get(f.Reserver, "CapacityReservation")!, "Inventory"));
        Assert.Same(f.Source, f.Get(f.Get(f.Reserver, "StockReservation")!, "Inventory"));
        Assert.Equal(1, f.Quantity(f.Source));
    }

    [Fact]
    public void CleanupLeavesForeignCapacityReservationUnchanged()
    {
        using var f = new NativeWardenReturnFixture();
        f.Call(f.Reserver, "ReserveCapacity", f.Source, f.Amount());
        ReleaseCapacity(f);
        Assert.Same(f.Source, f.Get(f.Get(f.Reserver, "CapacityReservation")!, "Inventory"));
    }

    [Theory]
    [InlineData("FertileAsh", 1, true, false)]
    [InlineData("Water", 2, true, false)]
    [InlineData("Water", 1, false, false)]
    [InlineData("Water", 1, true, true)]
    public void CleanupLeavesOtherReservationsAtTheSameStore(string good, int amount, bool fixedAmount, bool consume)
    {
        using var f = new NativeWardenReturnFixture();
        f.Reservation(f.Destination, good, amount, fixedAmount, consume);
        var before = f.Get(f.Reserver, "CapacityReservation");

        ReleaseCapacity(f);

        Assert.Equal(before, f.Get(f.Reserver, "CapacityReservation"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WalkingExitReleasesOnlyThePredictedDepositAndPreservesNativeCapacity(bool bookedByOtherJob)
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var destination = water.Bucket();
        f.AttachInventory(destination);
        f.Call(destination, "Enable");
        var unit = Activator.CreateInstance(f.Type("Timberborn.Goods", "GoodAmount"), "Water", 1)!;
        var reserver = RuntimeHelpers.GetUninitializedObject(f.Type("Timberborn.InventorySystem", "GoodReserver"));
        var resources = Get(f.Behavior, "_resources")!;
        var executor = Activator.CreateInstance(f.Mod("BorrowedDutyExecutor"), null, resources, null, null, null)!;
        var walk = new TimberbornFireWalkTests.Fixture();
        Set(executor, "_reserver", reserver);
        Set(executor, "_returnInventory", destination);
        Set(executor, "_returnBehavior", f.Behavior);
        Set(executor, "_movement", walk.Helper);
        f.AssignMissingDestination();
        f.StageRecovery(executor);
        Assert.Null(f.Call(f.Call(reserver, "get_CapacityReservation")!, "get_Inventory"));
        var returns = f.Call(resources, "get_WaterReturns")!;
        var other = Activator.CreateInstance(f.Mod("BorrowedDutyExecutor"), null, resources, null, null, null)!;
        Assert.True((bool)f.Call(returns, "TryStart", executor, destination)!);
        Assert.False((bool)f.Call(returns, "TryStart", other, destination)!);
        // An incoming bucket counts against other walks but leaves native capacity available.
        Assert.True((bool)f.Call(destination, "HasUnreservedCapacity", unit)!);
        if (bookedByOtherJob) f.Call(reserver, "ReserveCapacity", destination, unit);

        Assert.Equal("Success", f.Call(executor, "FinishReturn", false)!.ToString());
        Assert.True((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        Assert.Equal("Idle", f.Call(executor, "get_Phase")!.ToString());
        var booking = f.Call(reserver, "get_CapacityReservation")!;
        Assert.Same(bookedByOtherJob ? destination : null, f.Call(booking, "get_Inventory"));
        Assert.Equal(!bookedByOtherJob, f.Call(returns, "TryStart", other, destination));
        f.Call(resources, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void FullAtArrivalPreservesNativeWaterWithoutAnyTemporaryReservation()
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var destination = water.Bucket();
        f.AttachInventory(destination);
        f.Call(destination, "Enable");
        var unit = Activator.CreateInstance(f.Type("Timberborn.Goods", "GoodAmount"), "Water", 1)!;
        f.Call(destination, "GiveExisting", unit);
        var cargo = water.Bucket();
        f.Call(cargo, "GiveExisting", unit);
        var reserver = RuntimeHelpers.GetUninitializedObject(f.Type("Timberborn.InventorySystem", "GoodReserver"));
        var resources = Get(f.Behavior, "_resources")!;
        var executor = Activator.CreateInstance(f.Mod("BorrowedDutyExecutor"), null, resources, null, null, null)!;
        Set(executor, "_reserver", reserver);
        var equipment = Activator.CreateInstance(NativeManagedTestContext.ProxyContracts.LoadMod()
            .GetType("Wildfire.Timberborn.FireResponse.WardenEquipment")!, resources)!;
        f.Call(equipment, "InitializeInventory", cargo);
        Set(executor, "_equipment", equipment);
        f.AssignMissingDestination();
        // Actual arrival-operation refusal, with no supplied positive Unity/physical owner.
        f.Call(executor, "TryDepositAtArrival", destination);
        Assert.Equal(1, water.Stock(cargo));
        Assert.Equal(1, water.Stock(destination));
        Assert.Null(f.Call(f.Call(reserver, "get_CapacityReservation")!, "get_Inventory"));
        Assert.True((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        f.Call(resources, "ThrowIfSaveUnsafe");
    }

}
