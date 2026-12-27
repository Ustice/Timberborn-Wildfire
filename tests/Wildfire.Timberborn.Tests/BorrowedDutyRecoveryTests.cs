using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed partial class BorrowedDutyRecoveryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothInstallationOrdersPreserveNativeAndFertilizerAdjacency(bool fertilizerFirst)
    {
        using var f = new Fixture();
        var original = f.Roots.Order.Cast<object>().ToArray();
        if (fertilizerFirst) f.Roots.PostInitialize();
        f.AssignMissingDestination();
        f.Call(f.Behavior, "PostInitializeEntity");
        if (!fertilizerFirst) f.Roots.PostInitialize();
        Assert.True(f.Ready);
        Assert.True(f.Roots.Ready);
        var list = f.Roots.Order;
        Assert.Equal(list.IndexOf(f.Behavior) + 1, list.IndexOf(f.Roots.Recovery));
        Assert.Equal("WorkerRootBehavior", list[list.IndexOf(f.Roots.Recovery) + 1]!.GetType().Name);
        Assert.Equal(original, list.Cast<object>().Where(value => value != f.Behavior && value != f.Roots.Recovery));
        int version = f.Roots.Version;
        f.Call(f.Behavior, "PostInitializeEntity");
        f.Roots.PostInitialize();
        Assert.Equal(version, f.Roots.Version);
    }

    [Theory]
    [InlineData(true, true, "BorrowedDutyBehavior")]
    [InlineData(false, true, "FertilizerRecoveryRoot")]
    [InlineData(false, false, "WorkerRootBehavior")]
    public void UnfinishedReturnsGetFirstRefusalBeforeWork(bool water, bool fertilizer, string expected)
    {
        using var f = new Fixture();
        f.Roots.PostInitialize();
        f.AssignMissingDestination();
        f.Call(f.Behavior, "PostInitializeEntity");

        var trace = new List<string>();
        string winner = f.Roots.Arbitrate(name => name switch
        {
            "BorrowedDutyBehavior" => water,
            "FertilizerRecoveryRoot" => fertilizer,
            "WorkerRootBehavior" => true,
            _ => false
        }, trace);
        Assert.Equal(expected, winner);
        Assert.Contains("StrandedRootBehavior", trace);
        Assert.Contains("BorrowedDutyBehavior", trace);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisplacedReturnBlocksOnlyTheJobsThatDependOnItsPosition(bool moveFertilizer)
    {
        using var f = new Fixture();
        f.Roots.PostInitialize();
        f.AssignMissingDestination();
        f.Call(f.Behavior, "PostInitializeEntity");
        var roots = f.Roots.Order;
        var displaced = moveFertilizer ? f.Roots.Recovery : f.Behavior;
        roots.Remove(displaced);
        roots.Add(displaced);

        int version = f.Roots.Version;
        Assert.False(f.Ready);
        Assert.Equal(!moveFertilizer, f.Roots.Ready);
        f.Roots.PostInitialize();
        f.Call(f.Behavior, "PostInitializeEntity");
        Assert.False(f.Ready);
        Assert.Equal(!moveFertilizer, f.Roots.Ready);
        Assert.Equal(version, f.Roots.Version);
    }

    [Fact]
    public void NonparticipatingAdultAndLegacyEmptyBehaviorDoNotChangeNativeRoots()
    {
        using var f = new Fixture();
        f.NativeInitializeAgain();
        var roots = f.Roots.Order.Cast<object>().ToArray();
        f.Call(f.Behavior, "PostInitializeEntity");
        Assert.Equal(roots, f.Roots.Order.Cast<object>());
        Assert.False(f.Ready);
        Assert.True(f.Release(f.Call(f.Behavior, "Decide", new object?[] { null })!));
        Assert.Equal("BorrowedDutyBehavior", f.Call(f.Behavior, "get_ComponentName"));
    }

    [Fact]
    public void ChangedNativeOrderBecomesUnavailableWithoutRepeatedArbitrationExceptions()
    {
        using var f = new Fixture();
        f.AssignMissingDestination();
        f.Call(f.Behavior, "PostInitializeEntity");
        f.Roots.Order.Remove(f.Roots.Stranded);
        Assert.False(f.Ready);
        Assert.Contains("ordered adult roots", (string)f.Call(f.Behavior, "get_UnsupportedReason")!);
        Assert.True(f.Release(f.Call(f.Behavior, "Decide", new object?[] { null })!));
        Assert.True(f.Release(f.Call(f.Behavior, "Decide", new object?[] { null })!));
    }

    [Theory]
    [InlineData("CriticalNeederRootBehavior")]
    [InlineData("StrandedRootBehavior")]
    [InlineData("BorrowedDutyBehavior")]
    public void NativeArbitrationRespectsUrgentRootsAndDoesNotReturnDirectlyToRecovery(string winner)
    {
        using var f = new Fixture();
        f.AssignMissingDestination();
        f.Call(f.Behavior, "PostInitializeEntity");
        var trace = new List<string>();
        Assert.Equal(winner, f.Roots.Arbitrate(name => name == winner || name is "BorrowedDutyBehavior" or "WorkerRootBehavior", trace));
        Assert.DoesNotContain("WorkerRootBehavior", trace);
        if (winner != "BorrowedDutyBehavior") Assert.DoesNotContain("BorrowedDutyBehavior", trace);
        // Decision probes occupy the verified native list positions; not a positive Unity actor launch.
    }

    [Fact]
    public void ActorPersistenceRetainsMissingReturnIdentityWhileNativeManagerSavesOnlyForeignExecutor()
    {
        using var f = new Fixture();
        f.AssignMissingDestination();
        var serialized = f.SaveActor(f.WorkplaceIdle(), f.Wait);
        using var restored = new Fixture();
        var loader = restored.Loader(serialized);
        restored.LoadActor(loader, restored.WorkplaceIdle());
        Assert.True((bool)restored.Call(restored.Behavior, "get_ReturnAssigned")!);
        Assert.Null(restored.Call(restored.Behavior, "get_ReturnDestination"));
        Assert.Same(restored.Wait, Get(restored.Roots.Manager, "_runningExecutor"));
        Assert.False(restored.Ready); // Load did not install roots, plan movement or use stock.
        Assert.DoesNotContain(restored.Behavior, restored.Roots.Order.Cast<object>());
        restored.Call(restored.Behavior, "PostInitializeEntity");
        Assert.True(restored.Ready);
        // Manager never serialized the inactive borrowed executor's application/route state.
        Assert.False(restored.HasComponent(loader, "Wildfire.BorrowedDutyExecutor"));
    }

    [Fact]
    public void LegacyAbsentReturnComponentDoesNotInferAssignmentFromEquipment()
    {
        using var f = new Fixture();
        f.AssignMissingDestination();
        f.Call(f.Behavior, "Load", f.Loader(f.NewSerialized()));
        Assert.False((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        Assert.Null(f.Call(f.Behavior, "get_ReturnDestination"));
    }

    [Fact]
    public void ExactNativeWaterStockAdmissionRejectsReservedDisabledAndForeignContents()
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var inventory = water.Bucket();
        f.AttachInventory(inventory);
        var unit = Activator.CreateInstance(f.Type("Timberborn.Goods", "GoodAmount"), "Water", 1)!;
        bool HasWater() => (bool)f.Behavior.GetType().GetMethod("HasReturnWater", Flags)!.Invoke(null, [inventory])!;
        f.Call(inventory, "Enable");
        Assert.False(HasWater());
        f.Call(inventory, "GiveExisting", unit);
        Assert.True(HasWater());
        f.Call(inventory, "ReserveStock", unit);
        Assert.False(HasWater());
        f.Call(inventory, "UnreserveStock", unit);
        f.Call(inventory, "Disable");
        Assert.False(HasWater());
        f.Call(inventory, "Enable");
        var storage = Get(inventory, "_storage")!;
        f.Call(storage, "Add", Activator.CreateInstance(f.Type("Timberborn.Goods", "GoodAmount"), "Log", 1)!);
        Assert.False(HasWater());
        Assert.Equal(1, water.Stock(inventory));
    }

    [Fact]
    public void ReturnLaunchWithForeignCurrentExecutorRejectsBeforeTouchingMovementOrStock()
    {
        using var f = new Fixture();
        var executor = Activator.CreateInstance(f.Mod("BorrowedDutyExecutor"), new object?[5])!;
        Set(executor, "_manager", f.Roots.Manager);

        var manager = f.Roots.Manager;
        var running = manager.GetType().GetMethod("IsRunningExecutor")!
            .MakeGenericMethod(f.Type("Timberborn.BehaviorSystem", "IExecutor"));
        bool HasExecutor() => (bool)running.Invoke(manager, null)!;

        // A workplace can be choosing a job without owning movement yet.
        Set(manager, "_runningBehavior", f.WorkplaceIdle());
        Assert.False(HasExecutor());
        var walk = RuntimeHelpers.GetUninitializedObject(f.Type("Timberborn.WalkingSystem", "WalkToAccessibleExecutor"));
        var fertilizer = RuntimeHelpers.GetUninitializedObject(
            f.Native.LoadMod().GetType("Wildfire.Timberborn.Fertilizer.FertilizerRecoveryExecutor")!);
        foreach (var owner in new[] { f.Wait, walk, fertilizer })
        {
            Set(manager, "_runningExecutor", owner);
            Assert.True(HasExecutor());
            Assert.False((bool)f.Call(executor, "TryLaunchReturn", new object?[] { null, null })!);
            Assert.False((bool)f.Call(executor, "TryRecoverWater")!);
            Assert.Same(owner, Get(manager, "_runningExecutor"));
            Set(manager, "_runningExecutor", null);
            Assert.False(HasExecutor());
        }
    }

    [Fact]
    public void VolunteerNeedsBothTheCurrentReturnDestinationAndItsInstalledRecoveryOrder()
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var first = water.Bucket();
        var second = water.Bucket();
        bool ReadyFor(object store) => (bool)f.Call(f.Behavior, "RecoveryReadyFor", store)!;

        f.Call(f.Behavior, "RestoreReturn", first, false);
        Assert.False(ReadyFor(first));
        f.Call(f.Behavior, "PostInitializeEntity");
        Assert.True(ReadyFor(first));
        Assert.False(ReadyFor(second));

        f.Call(f.Behavior, "RestoreReturn", second, false);
        Assert.False(ReadyFor(first));
        Assert.True(ReadyFor(second));
        f.Roots.Order.Remove(f.Behavior);
        Assert.False(ReadyFor(second));
        Assert.Same(second, f.Call(f.Behavior, "get_ReturnDestination"));
    }

    [Fact]
    public void MissingStoreStillRequiresTheVolunteersOwnBucketAssignment()
    {
        using var f = new Fixture();
        bool Ready() => (bool)f.Call(f.Behavior, "RecoveryReadyFor", (object?)null)!;

        f.AssignMissingDestination();
        Assert.False(Ready());
        f.Call(f.Behavior, "PostInitializeEntity");
        Assert.True(Ready());
        f.Call(f.Behavior, "RestoreReturn", null, true);
        Assert.False(Ready());
        f.Call(f.Behavior, "Returned");
        Assert.False(Ready());
    }

    [Fact]
    public void ReturnReplacementCannotCreateAssignmentOrOverwriteANewerBinding()
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var old = water.Bucket();
        var newer = water.Bucket();
        var replacement = water.Bucket();
        // Missing assignment rejects before touching Unity liveness, route, cargo or reservations.
        Assert.False((bool)f.Call(f.Behavior, "TryReplaceReturnDestination", null, replacement)!);
        Assert.False((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        f.Call(f.Behavior, "RestoreReturn", newer, false);
        Assert.False((bool)f.Call(f.Behavior, "TryReplaceReturnDestination", old, replacement)!);
        Assert.Same(newer, f.Call(f.Behavior, "get_ReturnDestination"));
        f.Call(Get(f.Behavior, "_resources")!, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void ReturnReplacementCannotStealAnActiveNativeExecutor()
    {
        using var f = new Fixture();
        using var water = new NativeShorelineWaterFixture(NativeManagedTestContext.ProxyContracts);
        var replacement = water.Bucket();
        f.AssignMissingDestination();
        f.Call(f.Behavior, "PostInitializeEntity");
        Set(f.Roots.Manager, "_runningExecutor", f.Wait);
        Assert.False((bool)f.Call(f.Behavior, "TryReplaceReturnDestination", null, replacement)!);
        Assert.Null(f.Call(f.Behavior, "get_ReturnDestination"));
        Assert.Same(f.Wait, Get(f.Roots.Manager, "_runningExecutor"));
        Assert.True((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
    }

    [Fact]
    public void MissingRestoredDestinationEndsOnlyOwnedReturnAndRetainsIndependentAssignment()
    {
        using var f = new Fixture();
        using var actor = new NativeFertilizerSatchelFixture(NativeManagedTestContext.ProxyContracts);
        var walk = new TimberbornFireWalkTests.Fixture();
        var resources = Get(f.Behavior, "_resources")!;
        var executor = Activator.CreateInstance(f.Mod("BorrowedDutyExecutor"), null, resources, null, null, null)!;
        Set(executor, "_manager", f.Roots.Manager);
        Set(f.Roots.Manager, "_runningExecutor", executor);
        Set(executor, "_movement", walk.Helper);
        Set(executor, "_returnBehavior", f.Behavior);
        Set(executor, "_reserver", actor.Reserver);
        var mortal = RuntimeHelpers.GetUninitializedObject(f.Type("Timberborn.MortalSystem", "Mortal"));
        Set(mortal, "_character", actor.ModelActorAwake());
        Set(executor, "_mortal", mortal);
        Set(executor, "_restored", true);
        f.AssignMissingDestination();
        f.StageRecovery(executor);
        Assert.Equal("Success", f.Call(executor, "Tick", .01f)!.ToString());
        Assert.Equal("Idle", f.Call(executor, "get_Phase")!.ToString());
        Assert.True((bool)f.Call(f.Behavior, "get_ReturnAssigned")!);
        Assert.Contains("stop", walk.Trace);
        Assert.DoesNotContain("launch", walk.Trace);
        f.Call(resources, "ThrowIfSaveUnsafe");
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;
        internal readonly NativeAdultRecoveryFixture Roots = new();
        internal readonly object Behavior, Wait, Entity;
        internal Fixture()
        {
            var clock = NativePersistenceProxy.Create(Type("Timberborn.TimeSystem", "IDayNightCycle"), (_, _) => 0f);
            Behavior = Activator.CreateInstance(Mod("BorrowedDutyBehavior"),
                Activator.CreateInstance(Native.LoadMod().GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!), null, clock)!;
            Set(Behavior, "_manager", Roots.Manager);
            Wait = Activator.CreateInstance(Type("Timberborn.BehaviorSystem", "WaitExecutor"), new object?[] { null })!;
            Entity = RuntimeHelpers.GetUninitializedObject(Type("Timberborn.EntitySystem", "EntityComponent"));
            AttachBehaviors();
        }
        internal void AttachBehaviors(params object[] executors) =>
            Native.AttachComponents([Roots.Manager, Behavior, Wait, Entity, .. executors],
                Type("Timberborn.BehaviorSystem", "Behavior"), Type("Timberborn.BehaviorSystem", "IExecutor"));

        internal void NativeInitializeAgain()
        {
            Roots.ReinitializeWith(Behavior);
            Assert.Equal(10, Roots.Order.Count);
            Assert.DoesNotContain(Behavior, Roots.Order.Cast<object>());
        }
        internal void AttachInventory(object inventory)
        {
            var inventories = Activator.CreateInstance(Type("Timberborn.InventorySystem", "Inventories"))!;
            Native.AttachComponents([inventory, inventories]);
        }
        internal Type Type(string assembly, string name) => Native.LoadNative(assembly).GetType(assembly + "." + name)!;
        internal Type Mod(string name) => Native.LoadMod().GetType("Wildfire.Timberborn.FireBell." + name)!;
        internal bool Ready => (bool)Call(Behavior, "get_RecoveryReady")!;
        internal void StageRecovery(object actor) => Call(actor, "RestoreDuty", 3, .25f, false, false, true);
        internal void AssignMissingDestination() => Call(Behavior, "RestoreReturn", null, false);
        internal bool Release(object decision) => (bool)Call(decision, "get_ShouldReleaseNow")!;
        internal object NewSerialized() => Activator.CreateInstance(Type("Timberborn.WorldSerialization", "SerializedEntity"), Guid.NewGuid(), "Fixture.BorrowedAdult")!;
        internal object Loader(object serialized) => Activator.CreateInstance(Type("Timberborn.WorldPersistence", "EntityLoader"), serialized)!;
        internal bool HasComponent(object loader, string name)
        {
            var key = Activator.CreateInstance(Type("Timberborn.WorldPersistence", "ComponentKey"), name)!;
            return (bool)Call(loader, "HasComponent", key)!;
        }
        // A worker waiting for room in the bell can be doing an ordinary
        // workplace job while still holding an assigned bucket.
        internal object WorkplaceIdle()
        {
            var idle = RuntimeHelpers.GetUninitializedObject(Type("Timberborn.WorkSystem", "WaitInsideIdlyWorkplaceBehavior"));
            Native.AttachComponents([idle]); // Separate workplace, outside the actor's saved components.
            return idle;
        }

        internal object SaveActor(object runningBehavior, object executor)
        {
            Set(Roots.Manager, "_runningBehavior", runningBehavior);
            Set(Roots.Manager, "_runningExecutor", executor);
            var serialized = NewSerialized();
            var factory = Activator.CreateInstance(Type("Timberborn.WorldPersistence", "SerializedWorldFactory"), new object?[3])!;
            Call(factory, "SaveEntity", Entity, serialized);
            return serialized;
        }
        internal void LoadActor(object loader, object? resolvedBehavior)
        {
            // The native reference serializer needs a live Unity entity. Supply
            // only its result, then let the manager find and load the executor.
            Call(Behavior, "Load", loader);
            Assert.Null(Get(Roots.Manager, "_runningBehavior"));
            Assert.Null(Get(Roots.Manager, "_runningExecutor"));
            if (resolvedBehavior is not null) Set(Roots.Manager, "_runningBehavior", resolvedBehavior);
            Call(Roots.Manager, "Load", loader);
            Assert.Same(resolvedBehavior, Get(Roots.Manager, "_runningBehavior"));
        }
        internal object? Call(object target, string name, params object?[] args) => target.GetType().GetMethods(Flags)
            .Single(method => method.Name == name && !method.ContainsGenericParameters && method.GetParameters().Length == args.Length &&
                method.GetParameters().Select((parameter, index) => args[index] is null || parameter.ParameterType.IsInstanceOfType(args[index])).All(value => value)).Invoke(target, args);
        public void Dispose() => Roots.Dispose();
    }
    private static object? Get(object target, string name) => target.GetType().GetField(name, Flags)!.GetValue(target);
    private static void Set(object target, string name, object? value) => target.GetType().GetField(name, Flags)!.SetValue(target, value);
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
}
