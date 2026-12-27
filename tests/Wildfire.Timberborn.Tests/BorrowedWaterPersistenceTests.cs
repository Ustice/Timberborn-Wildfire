using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed partial class BorrowedDutyRecoveryTests
{
    [Theory]
    [InlineData(4)] // fetching
    [InlineData(5)] // waiting for real credit
    [InlineData(6)] // carrying to fire
    [InlineData(7)] // awaiting application
    [InlineData(3)] // consumed and returning
    public void LegacySaveWithoutADeliveryPlanCancelsWaterIntentOnFirstOwnedTick(int phase)
    {
        using var saved = new Fixture();
        var original = WaterExecutor(saved, phase);
        saved.AssignMissingDestination();
        saved.AttachBehaviors(original);
        var serialized = saved.SaveActor(saved.Behavior, original);

        using var restored = new Fixture();
        var executor = WaterExecutor(restored, 0);
        restored.AttachBehaviors(executor);
        var walk = new TimberbornFireWalkTests.Fixture();
        Set(executor, "_movement", walk.Helper);
        restored.LoadActor(restored.Loader(serialized), restored.Behavior);
        Assert.Same(executor, Get(restored.Roots.Manager, "_runningExecutor"));
        Assert.True((bool)restored.Call(executor, "get_OnWaterTrip")!);
        Assert.Null(Get(executor, "_waterTrip"));
        Assert.Empty(walk.Trace);
        Assert.True((bool)restored.Call(restored.Behavior, "get_ReturnAssigned")!);
        // None of the source, equipment, target, employer, navigation or simulator dependencies exist.
        // This verifies intent cancellation, not a positive actor pickup or full inventory restore.
        Assert.Equal("Success", restored.Call(executor, "Tick", .01f)!.ToString());
        Assert.Equal("Idle", restored.Call(executor, "get_Phase")!.ToString());
        Assert.False((bool)restored.Call(executor, "get_OnWaterTrip")!);
        Assert.True((bool)restored.Call(restored.Behavior, "get_ReturnAssigned")!);
        Assert.Equal(new[] { "stop", "release" }, walk.Trace);
        restored.Call(Get(restored.Behavior, "_resources")!, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void MissingRunningBehaviorSkipsTheSavedWaterTripButKeepsTheReturnAssignment()
    {
        using var saved = new Fixture();
        var carrying = WaterExecutor(saved, 6);
        saved.AssignMissingDestination();
        saved.AttachBehaviors(carrying);
        var serialized = saved.SaveActor(saved.Behavior, carrying);

        using var restored = new Fixture();
        var executor = WaterExecutor(restored, 0);
        restored.AttachBehaviors(executor);
        var loader = restored.Loader(serialized);
        Assert.True(restored.HasComponent(loader, "Wildfire.BorrowedDutyExecutor"));
        restored.LoadActor(loader, resolvedBehavior: null);

        Assert.Null(Get(restored.Roots.Manager, "_runningExecutor"));
        Assert.Equal("Idle", restored.Call(executor, "get_Phase")!.ToString());
        Assert.False((bool)restored.Call(executor, "get_OnWaterTrip")!);
        Assert.True((bool)restored.Call(restored.Behavior, "get_ReturnAssigned")!);
        restored.Call(restored.Behavior, "PostInitializeEntity");
        Assert.True(restored.Ready);
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    public void OnlyAnUncancelledDeliveryMayCarryAPlanThroughSave(int phase, bool eligible)
    {
        using var f = new Fixture();
        var executor = WaterExecutor(f, phase);
        Assert.Equal(eligible, f.Call(executor, "get_ActiveDelivery"));
        f.Call(executor, "RequestCancel");
        Assert.False((bool)f.Call(executor, "get_ActiveDelivery")!);
    }

    [Fact]
    public void PreparingRecoveryOutsideArbitrationLeavesCurrentJobAndUnassignedBehaviorInert()
    {
        using var f = new Fixture();
        f.Call(f.Behavior, "PostInitializeEntity");
        Set(f.Roots.Manager, "_runningExecutor", f.Wait);
        f.Call(f.Behavior, "PrepareRecovery");
        int version = f.Roots.Version;
        Assert.Same(f.Wait, Get(f.Roots.Manager, "_runningExecutor"));
        Assert.True((bool)f.Call(f.Behavior, "get_RecoveryPrepared")!);
        Assert.False(f.Ready);
        Assert.False((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        Assert.True(f.Release(f.Call(f.Behavior, "Decide", new object?[] { null })!));
        f.Call(f.Behavior, "PrepareRecovery");
        Assert.Equal(version, f.Roots.Version);
        var trace = new List<string>();
        Assert.Equal("WorkerRootBehavior", f.Roots.Arbitrate(name => name == "WorkerRootBehavior", trace));
        Assert.Contains("BorrowedDutyBehavior", trace);
        f.Call(Get(f.Behavior, "_resources")!, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void UnsupportedPreparationRefusesBeforeMutationWithoutPoisoningCurrentJob()
    {
        using var f = new Fixture();
        f.Call(f.Behavior, "PostInitializeEntity");
        f.Roots.Order.Remove(f.Roots.Stranded);
        int version = f.Roots.Version;
        var error = Assert.Throws<TargetInvocationException>(() => f.Call(f.Behavior, "PrepareRecovery"));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Contains("ordered adult roots", error.InnerException!.Message);
        Assert.Equal(version, f.Roots.Version);
        Assert.False((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        f.Call(Get(f.Behavior, "_resources")!, "ThrowIfSaveUnsafe");
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(5, true)]
    [InlineData(7, true)]
    public void CancelledTripKeepsRecoveryOnlyForActualCargo(int phase, bool full)
    {
        using var f = new Fixture();
        using var nativeWater = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var (executor, inventory, _) = CancelledWaterTrip(f, nativeWater, phase, full);
        f.Call(executor, "FinishWater");
        Assert.Equal(full ? 1 : 0, nativeWater.Stock(inventory));
        Assert.Equal(full, f.Call(f.Behavior, "get_ReturnAssigned"));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void EmptyRetreatDropsThePickupBindingBeforeTheNextSave(int phase)
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var (executor, inventory, _) = CancelledWaterTrip(f, water, phase, false);
        Assert.True((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        Assert.Equal("Running", f.Call(executor, "AbortWater", "return_unavailable")!.ToString());
        Assert.Equal("Returning", f.Call(executor, "get_Phase")!.ToString());
        Assert.False((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        Assert.Equal(0, water.Stock(inventory));
        Assert.False((bool)f.Call(executor, "get_ActiveDelivery")!);
    }

    [Fact]
    public void CancelingLoadedApplicationRetainsNativeBucketAndIndependentReturnBinding()
    {
        using var f = new Fixture();
        using var nativeWater = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var (executor, inventory, walk) = CancelledWaterTrip(f, nativeWater, 7, true);
        // Supplied application phase reaches the real cancellation resource disposition.
        // It does not fabricate a positive live actor or run a simulator step.
        Assert.Equal("Success", f.Call(executor, "AbortWater", "actor_ineligible")!.ToString());
        Assert.Equal(1, nativeWater.Stock(inventory));
        Assert.True((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        Assert.False((bool)f.Call(executor, "get_OnWaterTrip")!);
        Assert.Equal(new[] { "stop", "release" }, walk.Trace);
        f.Call(Get(f.Behavior, "_resources")!, "ThrowIfSaveUnsafe");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RetainedTankBecomesReturnableWhenTheIdleWardenLosesTheJob(bool initialized)
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var (courier, inventory, _) = CancelledWaterTrip(f, water, 0, true);
        f.Call(f.Behavior, "Returned");
        Set(f.Behavior, "_executor", courier);
        Set(f.Behavior, "_equipment", Get(courier, "_equipment"));
        var worker = RuntimeHelpers.GetUninitializedObject(f.Type("Timberborn.WorkSystem", "Worker"));
        var type = f.Native.LoadMod().GetType("Wildfire.Timberborn.FireResponse.WardenExecutor")!;
        var warden = Activator.CreateInstance(type, new object?[4])!;
        Set(warden, "_worker", worker);
        if (initialized) f.Call(f.Behavior, "PostInitializeEntity");
        f.Call(f.Behavior, "RetainWardenTank", warden);
        if (!initialized) f.Call(f.Behavior, "PostInitializeEntity");

        // No Unity scene here. Start after retention, with the job already gone.
        Assert.False(f.Ready);
        Assert.Contains(f.Behavior, f.Roots.Order.Cast<object>());
        int version = f.Roots.Version;
        // Defer the walk to isolate the change in ownership from pathfinding.
        f.Call(f.Behavior, "Defer");
        Assert.True(f.Release(f.Call(f.Behavior, "Decide", new object?[] { null })!));
        Assert.True(f.Ready);
        Assert.True((bool)f.Call(f.Behavior, "get_ReturningTank")!);
        Assert.Equal(version, f.Roots.Version);
        Assert.Equal(1, water.Stock(inventory));
    }

    [Theory]
    [InlineData(true, 0, true, true)]
    [InlineData(false, 0, true, true)]
    [InlineData(true, 0, false, false)]
    [InlineData(true, 5, true, false)]
    public void FormerWardenHandsOnlyIdleWaterToRecovery(bool initialized, int phase, bool full, bool expected)
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var (executor, inventory, _) = CancelledWaterTrip(f, water, phase, full);
        f.Call(f.Behavior, "Returned");
        Set(f.Behavior, "_executor", executor);
        Set(f.Behavior, "_equipment", Get(executor, "_equipment")!);
        if (initialized) f.Call(f.Behavior, "PostInitializeEntity");
        f.Call(f.Behavior, "AdoptWardenWater");
        if (!initialized) f.Call(f.Behavior, "PostInitializeEntity");
        Assert.Equal(expected, f.Ready);
        Assert.Null(f.Call(f.Behavior, "get_ReturnDestination"));
        int version = f.Roots.Version;
        f.Call(f.Behavior, "AdoptWardenWater");
        Assert.Equal(version, f.Roots.Version);
        Assert.Equal(full ? 1 : 0, water.Stock(inventory));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SavedReturnKeepsTheRightGearUntilTheUnitIsDeposited(bool tank)
    {
        using var saved = new Fixture();
        using var restored = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var (source, _, _) = CancelledWaterTrip(saved, water, 0, true);
        if (tank)
        {
            saved.Call(saved.Behavior, "Returned");
            Set(saved.Behavior, "_executor", source);
            Set(saved.Behavior, "_equipment", Get(source, "_equipment")!);
            saved.Call(saved.Behavior, "AdoptWardenWater");
        }
        var serialized = saved.NewSerialized();
        var saver = Activator.CreateInstance(saved.Type("Timberborn.WorldPersistence", "EntitySaver"), serialized)!;
        saved.Call(saved.Behavior, "Save", saver);
        restored.Call(restored.Behavior, "Load", restored.Loader(serialized));
        var actor = WaterExecutor(restored, 0);
        Assert.True((bool)restored.Call(restored.Behavior, "get_ReturnAssigned")!);
        Assert.False((bool)restored.Call(actor, "get_CarriesTank")!);
        Assert.False((bool)restored.Call(actor, "get_CarriesBucket")!);
        restored.StageRecovery(actor);
        Assert.Equal(tank, restored.Call(actor, "get_CarriesTank"));
        Assert.Equal(!tank, restored.Call(actor, "get_CarriesBucket"));
        restored.Call(restored.Behavior, "Returned");
        Assert.False((bool)restored.Call(restored.Behavior, "get_ReturningTank")!);
        Assert.False((bool)restored.Call(actor, "get_CarriesBucket")!);
    }

    private static (object Executor, object Inventory, TimberbornFireWalkTests.Fixture Walk) CancelledWaterTrip(
        Fixture f, NativeShorelineWaterFixture nativeWater, int phase, bool full)
    {
        var inventory = nativeWater.Bucket();
        f.AttachInventory(inventory);
        f.Call(inventory, "Enable");
        if (full) f.Call(inventory, "GiveExisting", Activator.CreateInstance(f.Type("Timberborn.Goods", "GoodAmount"), "Water", 1)!);
        var equipmentType = NativeManagedTestContext.ProxyContracts.LoadMod().GetType("Wildfire.Timberborn.FireResponse.WardenEquipment")!;
        var equipment = Activator.CreateInstance(equipmentType, Get(f.Behavior, "_resources"))!;
        f.Call(equipment, "InitializeInventory", inventory);
        var executor = WaterExecutor(f, phase);
        Set(executor, "_equipment", equipment);
        var walk = new TimberbornFireWalkTests.Fixture();
        Set(executor, "_movement", walk.Helper);
        f.AssignMissingDestination();
        f.Call(executor, "RequestCancel");
        return (executor, inventory, walk);
    }

    [Theory]
    [InlineData(BorrowedDutyPhase.AwaitingCredit)]
    [InlineData(BorrowedDutyPhase.AwaitingApplication)]
    public void OnlyTheOwnedReadyCallbackCanRejectARecalledPlanBeforeTheActorTick(BorrowedDutyPhase phase)
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        bool loaded = phase == BorrowedDutyPhase.AwaitingApplication;
        var (executor, inventory, walk) = CancelledWaterTrip(f, water, (int)phase, loaded);
        // Recall between load and the first owned tick invalidates the plan
        // before any station or route lookup. Supply no live Unity objects.
        var plan = RuntimeHelpers.GetUninitializedObject(f.Mod("SavedWaterTrip"));
        Set(executor, "_deliveryOnLoad", plan);
        Set(executor, "_restored", true);
        var ready = ObservableField(f);
        Set(executor, "_field", ready);

        void Collect() => f.Call(executor, "TryCollectPendingWater");
        void Prepare()
        {
            var args = new object?[] { null, null };
            Assert.False((bool)f.Call(executor, "TryPrepareWaterApplication", args)!);
            Assert.Null(args[1]);
        }

        Action matching = loaded ? Prepare : Collect;
        Action other = loaded ? Collect : Prepare;
        matching(); // No native owner yet.
        Assert.Same(plan, Get(executor, "_deliveryOnLoad"));
        Set(f.Roots.Manager, "_runningExecutor", executor);
        Set(executor, "_field", ObservableField(f, enabled: false));
        matching();
        Assert.Same(plan, Get(executor, "_deliveryOnLoad"));
        Set(executor, "_field", ready);
        other();
        Assert.Same(plan, Get(executor, "_deliveryOnLoad"));
        matching();
        Assert.Null(Get(executor, "_deliveryOnLoad"));
        Assert.Empty(walk.Trace);
        Assert.True((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);

        SetLivingWorker(f, executor);
        Assert.Equal(loaded ? "Success" : "Running", f.Call(executor, "Tick", .01f)!.ToString());
        Assert.Equal(loaded ? "Idle" : "Returning", f.Call(executor, "get_Phase")!.ToString());
        if (loaded) Assert.Equal(new[] { "stop", "release" }, walk.Trace);
        else Assert.Empty(walk.Trace);
        Assert.Equal(loaded ? 1 : 0, water.Stock(inventory));
        Assert.Equal(loaded, f.Call(f.Behavior, "get_ReturnAssigned"));
        f.Call(Get(f.Behavior, "_resources")!, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void RestoredPhaseAloneCannotPublishPickupOrApplication()
    {
        using var f = new Fixture();
        var executor = WaterExecutor(f, 7);
        Set(executor, "_restored", true);
        f.Call(executor, "TryCollectPendingWater"); // no trip can be reconstructed from saved phase
        var args = new object?[] { null, null };
        Assert.False((bool)executor.GetType().GetMethod("TryPrepareWaterApplication", Flags)!.Invoke(executor, args)!);
        Assert.Null(args[1]);
        Assert.True((bool)f.Call(executor, "get_OnWaterTrip")!); // observation did not mutate restore state
    }

    private static object WaterExecutor(Fixture f, int phase)
    {
        var executor = Activator.CreateInstance(f.Mod("BorrowedDutyExecutor"), null, Get(f.Behavior, "_resources"), null, null, null)!;
        Set(executor, "_manager", f.Roots.Manager);
        Set(executor, "_returnBehavior", f.Behavior);
        f.Call(executor, "RestoreDuty", phase, .25f, false, phase != 0, false);
        return executor;
    }
}
