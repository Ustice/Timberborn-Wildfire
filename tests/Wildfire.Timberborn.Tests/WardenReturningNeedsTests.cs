using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class WardenReturningNeedsTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void NativeManagerReleasesReturningWardenForCriticalNeedWithoutSpendingWater(bool critical, bool unsafePosition)
    {
        var f = new Fixture(critical, unsafePosition);
        f.Tick();
        Assert.Equal(1, f.Water);
        Assert.False((bool)f.Call(f.Resources, "get_IsIndeterminate")!);
        f.Call(f.Resources, "ThrowIfSaveUnsafe");
        if (critical)
        {
            Assert.Null(f.Get(f.Manager, "_runningExecutor"));
            Assert.Equal("Idle", f.Call(f.Executor, "get_Phase")!.ToString());
            Assert.Equal("Interrupted", f.Call(f.Executor, "get_ResponseReason")!.ToString());
            Assert.Equal(new[] { "stop", "release" }, f.Walk.Trace);
        }
        else
        {
            Assert.Same(f.Executor, f.Get(f.Manager, "_runningExecutor"));
            Assert.Equal("Returning", f.Call(f.Executor, "get_Phase")!.ToString());
            Assert.Empty(f.Walk.Trace);
        }
    }

    [Theory]
    [InlineData(true, "Interrupted", "Critical needs; water retained")]
    [InlineData(false, "TimedOut", "Response timed out; water retained")]
    public void RestoredReturnChecksCriticalNeedsAndTimeoutBeforeReplanning(bool critical, string reason, string status)
    {
        var f = new Fixture(critical, unsafePosition: true);
        f.RestoreReturn(2f, status);
        // Both the timeout and the saved route are due. No station or navigator
        // is supplied, so starting a new walk here would also fail this test.
        f.Call(f.Executor, "Tick", .01f);

        Assert.Equal("Idle", f.Call(f.Executor, "get_Phase")!.ToString());
        Assert.Equal(reason, f.Call(f.Executor, "get_ResponseReason")!.ToString());
        Assert.Equal(1, f.Water);
        Assert.Equal(new[] { "stop", "release" }, f.Walk.Trace);
        f.Call(f.Resources, "ThrowIfSaveUnsafe");
    }

    [Fact]
    public void CriticalNeedDoesNotBypassIndeterminateDeliveryHold()
    {
        var f = new Fixture(critical: true, unsafePosition: true);
        f.Call(f.Resources, "InvalidateAfterLifecycleFailure");
        f.Tick();
        Assert.Same(f.Executor, f.Get(f.Manager, "_runningExecutor"));
        Assert.Equal("Returning", f.Call(f.Executor, "get_Phase")!.ToString());
        Assert.Equal(1, f.Water);
        Assert.Equal(new[] { "pause" }, f.Walk.Trace);
        Assert.Throws<TargetInvocationException>(() => f.Call(f.Resources, "ThrowIfSaveUnsafe"));
    }

    // Native manager/needs/stock methods with supplied components and current executor. The existing
    // concrete walk protocol driver replaces Unity-only movement; no GameObject or urgent route proof.
    private sealed class Fixture
    {
        private readonly NativeManagedTestContext _native = NativeManagedTestContext.ProxyContracts;
        private readonly Assembly _mod;
        private readonly object _inventory;
        internal readonly TimberbornFireWalkTests.Fixture Walk = new() { Stopped = true, TickStatus = "Running", Mode = "Escape" };
        internal object Resources { get; }
        internal object Executor { get; }
        internal object Manager { get; }
        internal int Water => (int)Call(_inventory, "AmountInStock", "Water")!;
        internal Fixture(bool critical, bool unsafePosition)
        {
            _mod = _native.LoadMod();
            Resources = New("Resources.NativeResourceCoordinator");
            var field = ObservableField(unsafePosition);
            Executor = New("FireResponse.WardenExecutor", field, null, Resources, null, null);
            var sortie = Get(Executor, "_sortie")!;
            Call(sortie, "Cancel");
            Call(sortie, "TakePendingWalk"); // Walk driver below supplies an already installed return.
            Set(Executor, "_movement", Walk.Helper);
            // Avoid unsupported Unity Debug ECall only; the production status outcome remains asserted.
            Set(Executor, "_status", "Critical needs; water retained");
            var character = Activator.CreateInstance(T("Timberborn.Characters", "Character"),
                Activator.CreateInstance(T("Timberborn.SingletonSystem", "EventBus")), null, null)!;
            var mortal = Blank("Timberborn.MortalSystem", "Mortal"); Set(mortal, "_character", character);
            Set(Executor, "_mortal", mortal);
            var need = Blank("Timberborn.NeedSystem", "Need"); Set(need, "<IsCritical>k__BackingField", critical);
            var array = Array.CreateInstance(need.GetType(), 1); array.SetValue(need, 0);
            var needs = Blank("Timberborn.NeedSystem", "Needs"); Set(needs, "_needArray", array);
            var manager = Blank("Timberborn.NeedSystem", "NeedManager"); Set(manager, "_needs", needs);
            Assert.Equal(critical, Call(manager, "AnyNeedIsInCriticalState")); Set(Executor, "_needs", manager);
            _inventory = Blank("Timberborn.InventorySystem", "Inventory");
            var storage = Activator.CreateInstance(T("Timberborn.Goods", "GoodRegistry"))!;
            Call(storage, "Add", Activator.CreateInstance(T("Timberborn.Goods", "GoodAmount"), "Water", 1));
            Set(_inventory, "_storage", storage); // Native inventory remains the only quantity owner.
            var equipment = New("FireResponse.WardenEquipment", Resources);
            Set(equipment, "<Inventory>k__BackingField", _inventory); Set(Executor, "_equipment", equipment);
            Set(Executor, "_worker", Blank("Timberborn.WorkSystem", "Worker"));
            var recovery = New("FireBell.BorrowedDutyBehavior", Resources, null, null);
            Set(recovery, "_executor", New("FireBell.BorrowedDutyExecutor", null, Resources, null, null, null));
            Set(recovery, "_equipment", equipment);
            Set(Executor, "_returnBehavior", recovery);
            Manager = Blank("Timberborn.BehaviorSystem", "BehaviorManager");
            Set(Manager, "_tickService", NativePersistenceProxy.Create(T("Timberborn.TickSystem", "ITickService"), (_, _) => .01f));
            Set(Manager, "_dayNightCycle", NativePersistenceProxy.Create(T("Timberborn.TimeSystem", "IDayNightCycle"), (_, _) => .01f));
            Set(Manager, "_runningExecutor", Executor); Set(Executor, "_behaviorManager", Manager);
        }
        private object ObservableField(bool unsafePosition)
        {
            var runtime = RuntimeHelpers.GetUninitializedObject(_mod.GetType("Wildfire.Timberborn.Runtime.TimberbornFireRuntime")!);
            var initialization = New("Runtime.TimberbornRuntimeInitialization");
            var store = NativePersistenceProxy.Create(_mod.GetType("Wildfire.Timberborn.Settings.IWildfireReleaseSettingsStore")!,
                (method, _) => method.Name == "get_SourceName" ? "fixture" : method.ReturnType.GetMethod("Missing")!.Invoke(null, null));
            Set(runtime, "_releaseSettings", New("Settings.WildfireReleaseSettings", store));
            Set(runtime, "_resources", Resources); Set(runtime, "<Initialization>k__BackingField", initialization);
            Call(initialization, "Load");
            Call(initialization, "Update", (Func<FireGrid>)(() => new(1, 1, 1)), (Func<bool>)(() => true), (Action<FireGrid>)(_ => { }));
            Set(runtime, "_fireSystem", New("Runtime.TimberbornFireSystem", new TimberbornIncompleteDispatchTests.Simulator()));
            Set(runtime, "_observedCellsReader", NativePersistenceProxy.Create(_mod.GetType("Wildfire.Timberborn.Simulation.ITimberbornCellFieldReader")!,
                (_, _) => new[] { PackedCell.Pack(1, unsafePosition ? 3 : 0, 1, 0, 0, 0) }));
            Set(runtime, "_observedTransportReader", NativePersistenceProxy.Create(_mod.GetType("Wildfire.Timberborn.Simulation.ITimberbornTransportFieldReader")!, (_, _) => new uint[] { 0 }));
            var field = New("FireSafety.FireSafetyField", runtime, null, null, null);
            Assert.True((bool)Call(field, "get_ObservationAvailable")!);
            var position = Activator.CreateInstance(_native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3")!)!;
            Assert.Equal(!unsafePosition, Call(field, "SafePosition", position));
            return field;
        }
        internal void RestoreReturn(float hours, string expectedStatus)
        {
            var sortie = Get(Executor, "_sortie")!;
            int returning = Convert.ToInt32(Call(Executor, "get_Phase"));
            Call(sortie, "Restore", returning, hours);
            Set(Executor, "_status", expectedStatus); // Suppress Unity-only logging as in the constructor.
        }

        internal void Tick() => Call(Manager, "TickRunningExecutor");
        private object New(string name, params object?[] args) => Activator.CreateInstance(_mod.GetType("Wildfire.Timberborn." + name)!, args)!;
        private Type T(string assembly, string name) => _native.LoadNative(assembly).GetType(assembly + "." + name)!;
        private object Blank(string assembly, string name) => RuntimeHelpers.GetUninitializedObject(T(assembly, name));
        private static void Set(object owner, string field, object? value) => owner.GetType().GetField(field, Flags)!.SetValue(owner, value);
        internal object? Get(object owner, string field) => owner.GetType().GetField(field, Flags)!.GetValue(owner);
        internal object? Call(object owner, string method, params object?[] args) => owner.GetType().GetMethods(Flags)
            .Single(m => m.Name == method && m.GetParameters().Length == args.Length).Invoke(owner, args);
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    }
}
