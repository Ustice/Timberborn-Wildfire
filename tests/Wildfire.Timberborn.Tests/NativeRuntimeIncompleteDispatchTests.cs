using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed partial class NativeRuntimeIncompleteDispatchTests
{
    [Fact]
    public void DispatchDurationsUseTheDecimalPointExpectedByTheRecorder()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = culture;
            f.Dispatch();
        }
        finally { CultureInfo.CurrentCulture = previous; }

        var reports = f.Messages.Where(m => m.StartsWith("wildfire_timberborn_dispatch_completed ")).ToArray();
        var followups = f.Messages.Where(m => m.StartsWith("wildfire_timberborn_followup_profile ")).ToArray();
        if (!TimberbornStepLog.Enabled)
        {
            Assert.Empty(reports);
            Assert.Empty(followups);
            return;
        }
        Assert.Matches(@" elapsed_ms=[0-9]+\.[0-9]{3}$", Assert.Single(reports));
        Assert.Matches(@" qa_gatherer_ms=[0-9]+\.[0-9]{3} ", Assert.Single(followups));
        Assert.Matches(@" completed_events_ms=[0-9]+\.[0-9]{3}$", Assert.Single(followups));
    }

    [Fact]
    public void LegacyMembershipRetryKeepsNewChangesAndOnlyReportsTimingsWhenEnabled()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var calls = 0;
        f.AttachLegacyInputs(changed =>
        {
            if (++calls == 1)
            {
                Assert.Equal(first, Assert.Single(changed));
                f.ChangeMembership(second);
                throw new IOException("membership read failed");
            }
            Assert.Equal(2, changed.Count);
            Assert.Contains(first, changed);
            Assert.Contains(second, changed);
        });

        f.ChangeMembership(first);
        Assert.IsType<IOException>(InnerFailure(f.Dispatch));
        Assert.False(f.Poisoned);
        Assert.Equal(0, f.Simulator.Swaps);
        f.Dispatch();
        Assert.Equal(2, calls);
        Assert.Equal(1, f.Simulator.Swaps);

        var profiles = f.Messages.Where(m => m.StartsWith("wildfire_native_inputs_profile ")).ToArray();
        if (TimberbornStepLog.Enabled)
            Assert.StartsWith("wildfire_native_inputs_profile tick=1 membership=True retirement=False ", Assert.Single(profiles));
        else Assert.Empty(profiles);
    }

    [Fact]
    public void ExplicitResourceStepPublishesTickAndRuntimeFollowupsBeforeSaveAdmission()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.DispatchResource();
        Assert.Equal(1u, f.LastTick);
        Assert.Equal(1, f.Simulator.Swaps);
        Assert.False(f.Poisoned);
        Assert.Equal(1, f.PositionReads);
        Assert.Equal(TimberbornStepLog.Enabled, f.Messages.Any(message => message.StartsWith("wildfire_timberborn_beaver_field_exposure")));
        var save = Assert.Throws<TargetInvocationException>(f.SaveAdmission);
        Assert.IsType<ArgumentNullException>(save.InnerException);
    }

    [Fact]
    public void ExplicitResourceStepSynchronizationFailureBlocksSaveAndFurtherDispatch()
    {
        var f = new Fixture(synchronizationAlreadyComplete: false);
        var error = Assert.Throws<TargetInvocationException>(f.DispatchResource);
        Assert.Contains("transport field observations", error.InnerException!.Message);
        Assert.Equal(1u, f.LastTick);
        Assert.Equal(1, f.Simulator.Swaps);
        Assert.True(f.Poisoned);
        Assert.Throws<TargetInvocationException>(f.SaveAdmission);
        Assert.Throws<TargetInvocationException>(f.DispatchResource);
        Assert.Equal(1, f.Simulator.Swaps);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EscapedRuntimeSynchronizationFailureBlocksActualSaveAndNextDispatch(bool warningAlsoFails)
    {
        var f = new Fixture(synchronizationAlreadyComplete: false);
        f.FailWarnings = warningAlsoFails;
        var error = Assert.Throws<TargetInvocationException>(f.Dispatch);
        Assert.Contains("transport field observations", error.InnerException!.Message);
        Assert.Equal(1, f.Simulator.Swaps);
        Assert.True(f.Poisoned);
        var save = Assert.Throws<TargetInvocationException>(f.SaveAdmission);
        Assert.IsType<InvalidOperationException>(save.InnerException); // Existing resource guard runs before saver validation.
        Assert.Throws<TargetInvocationException>(f.Dispatch);
        Assert.Equal(1, f.Simulator.Swaps);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedCompletedTickListenerPreservesCauseAndBlocksBothDispatchPaths(bool explicitResource)
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        var cause = new IOException("failure while handling a completed fire tick");
        f.OnCompleted(step =>
        {
            Assert.Equal(1u, step.Tick);
            Assert.Equal(step.Tick, f.LastTick);
            Assert.Equal(1, f.PositionReads);
            Assert.False(f.Poisoned);
            Assert.IsType<InvalidOperationException>(InnerFailure(f.SaveAdmission));
            throw cause;
        });

        Assert.Same(cause, InnerFailure(explicitResource ? f.DispatchResource : f.Dispatch));
        Assert.True(f.Poisoned);
        Assert.IsType<InvalidOperationException>(InnerFailure(f.SaveAdmission));
        Assert.IsType<InvalidOperationException>(InnerFailure(f.Dispatch));
        Assert.IsType<InvalidOperationException>(InnerFailure(f.DispatchResource));
        Assert.Equal(1, f.Simulator.Swaps);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedInputPreparationAllowsSavingAndRetry(bool explicitResource)
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        var cause = new IOException("failed before dispatch");
        f.PrepareRepeatedInput();
        f.Simulator.OnRegisterChange = () => throw cause;
        Action dispatch = explicitResource ? f.DispatchResource : f.Dispatch;

        Assert.Same(cause, InnerFailure(dispatch));
        Assert.False(f.Poisoned);
        Assert.Equal(0, f.Simulator.Swaps);
        Assert.IsType<ArgumentNullException>(InnerFailure(f.SaveAdmission));

        f.Simulator.OnRegisterChange = null;
        dispatch();
        Assert.Equal(1, f.Simulator.Swaps);
        Assert.Equal(1, f.PositionReads);
    }

    [Fact]
    public void RuntimeObservationalLogAfterReturnedFollowupsDoesNotPoisonNativeSaveAdmission()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.FailFinalRuntimeLog = true;
        if (TimberbornStepLog.Enabled)
        {
            var error = Assert.Throws<TargetInvocationException>(f.Dispatch);
            Assert.IsType<IOException>(error.InnerException);
        }
        else f.Dispatch();
        Assert.Equal(1, f.Simulator.Swaps);
        Assert.False(f.Poisoned);
        Assert.DoesNotContain(f.Warnings, message => !message.StartsWith("wildfire_timberborn_runtime_dispatch_failed"));
        Assert.Equal(1, f.PositionReads);
        Assert.Equal(TimberbornStepLog.Enabled, f.Messages.Any(message => message.StartsWith("wildfire_timberborn_beaver_field_exposure")));
        var save = Assert.Throws<TargetInvocationException>(f.SaveAdmission);
        Assert.IsType<ArgumentNullException>(save.InnerException); // Guard admitted save; this fixture supplies no actual saver.
    }

    private sealed partial class Fixture
    {
        private readonly NativeManagedTestContext _native = NativeManagedTestContext.ProxyContracts;
        internal readonly TimberbornIncompleteDispatchTests.Simulator Simulator = new();
        private readonly object _runtime;
        private readonly object _resources;
        private readonly object _system;
        private long _update;
        internal bool FailFinalRuntimeLog;
        internal bool FailWarnings;
        internal int PositionReads;
        internal Action? OnPositions;
        internal Action? OnFinalLog;

        // The player build ends immediately after the followups. Probe a real
        // provider in that build so save guards are exercised in both modes.
        internal void DuringDispatch(Action probe)
        {
            if (TimberbornStepLog.Enabled) OnFinalLog = probe;
            else OnPositions = probe;
        }
        internal List<string> Messages = new();
        internal List<string> Warnings = new();
        internal bool Poisoned => (bool)_resources.GetType().GetProperty("IsIndeterminate")!.GetValue(_resources)!;

        internal Fixture(bool synchronizationAlreadyComplete)
        {
            _resources = New("Resources.NativeResourceCoordinator");
            Call(_resources, "Attach", Simulator);
            var system = New("Runtime.TimberbornFireSystem", Simulator);
            _system = system;
            system.GetType().GetProperty("HostDispatch", Flags)!.SetValue(system, _resources);
            var dispatcher = New("Runtime.TimberbornFixedCadenceFireDispatcher", system);
            _runtime = RuntimeHelpers.GetUninitializedObject(M("Runtime.TimberbornFireRuntime"));
            Set(_runtime, "_resources", _resources);
            Set(_runtime, "_fireSystem", system);
            Set(_runtime, "_dispatcher", dispatcher);
            var log = Proxy("Runtime.ITimberbornFireLogSink", (method, args) =>
            {
                string message = (string)args[0]!;
                if (message.StartsWith("wildfire_timberborn_runtime_dispatched ")) OnFinalLog?.Invoke();
                if (method.Name == "Warning")
                {
                    Warnings.Add(message);
                    if (FailWarnings) throw new IOException("failure diagnostic");
                }
                else Messages.Add(message);
                if (FailFinalRuntimeLog && message.StartsWith("wildfire_timberborn_runtime_dispatched"))
                    throw new IOException("runtime observation after completion");
                return null;
            });
            Set(_runtime, "_logSink", log);
            Set(system, "_logSink", log);
            var clock = NativePersistenceProxy.Create(_native.LoadNative("Timberborn.TimeSystem")
                .GetType("Timberborn.TimeSystem.IDayNightCycle")!, (method, _) =>
                method.Name == "get_DayNumber" ? 0 : throw new InvalidOperationException(method.Name));
            Set(_runtime, "_dayNightCycle", clock);
            var ash = New("Ash.TimberbornAshFieldService", log);
            Set(_runtime, "_ashFieldService", ash);
            var surface = New("Visuals.TimberbornGpuVisualFieldSurface", log);
            Set(_runtime, "_gpuFieldRenderer", New("Visuals.TimberbornGpuFieldRendererSink", surface, log));
            var synchronizer = New("Ash.TimberbornAshFieldSynchronizer", ash);
            // Test successful followup completion with the already-synchronized current tick;
            // no fake native/GPU transport read or Unity renderer is supplied.
            if (synchronizationAlreadyComplete) Set(synchronizer, "_lastSyncTick", (uint?)1);
            Set(_runtime, "_ashFieldSynchronizer", synchronizer);
            Set(_runtime, "_taintedAshSoilPoisoningService", New("Ash.TimberbornTaintedAshSoilPoisoningService", null, log));
            var positions = Proxy("Beavers.ITimberbornBeaverPositionProvider", (_, _) =>
            {
                PositionReads++;
                OnPositions?.Invoke();
                return M("Beavers.TimberbornBeaverPositionSnapshot").GetMethod("Unavailable")!.Invoke(null, ["fixture-no-native-positions"]);
            });
            var visual = Proxy("Visuals.ITimberbornGpuVisualFieldSurface", (method, _) => throw new InvalidOperationException(method.Name));
            var registry = Activator.CreateInstance(NativeSmokeDeliveryFixture.T("Timberborn.EntitySystem", "EntityRegistry"))!;
            var loc = NativePersistenceProxy.Create(NativeSmokeDeliveryFixture.T("Timberborn.Localization", "ILoc"), (_, args) => args[0]);
            Set(_runtime, "_residents", New("Beavers.ResidentExposure", registry, positions, visual, loc, log,
                Activator.CreateInstance(NativeSmokeDeliveryFixture.T("Timberborn.SingletonSystem", "EventBus"))));
            var notifications = Proxy("Alerts.ITimberbornPlayerNotificationSink", (method, _) => throw new InvalidOperationException(method.Name));
            Set(_runtime, "_playerFireAlerts", New("Alerts.TimberbornPlayerFireAlertSink", notifications, log, 1u));
        }

        internal void ChangeMembership(Guid id) => Call(_runtime, "NotifyNativeMembershipChanged", id, false);

        internal void AttachLegacyInputs(Action<IReadOnlyCollection<Guid>> refresh)
        {
            Set(_runtime, "_changedNativeEntities", new HashSet<Guid>());
            Set(_runtime, "_vacatedTreeCells", New("Runtime.TimberbornVacatedFuelCells"));
            Set(_runtime, "_fertilizerCleanup", New("Fertilizer.FertilizerCleanup", null, null, null));
            // No retired cells or worked plots. Only membership needs a native read.
            Call(_runtime, "AttachNativeFireInputs", null, refresh);
        }

        internal void OnCompleted(Action<Wildfire.Core.GpuFireStepResult> listener) =>
            _runtime.GetType().GetEvent("CompletedFireTick", Flags)!.GetAddMethod(true)!.Invoke(_runtime, [listener]);
        internal void Dispatch() => Call(_runtime, "DispatchFireUpdate",
            New("Runtime.TimberbornFireUpdate", ++_update, TimeSpan.FromSeconds(1)));
        internal uint? LastTick => (uint?)_system.GetType().GetProperty("LastTick")!.GetValue(_system);
        internal void DispatchResource() => Call(_runtime, "DispatchResourceStep",
            new Func<Wildfire.Core.GpuFireStepResult>(() => (Wildfire.Core.GpuFireStepResult)Call(_resources, "Tick")!));
        internal void PrepareRepeatedInput() => Call(_system.GetType().GetProperty("SustainedIgnition")!.GetValue(_system)!,
            nameof(Runtime.TimberbornSustainedIgnitionScheduler.RepeatAfterFirst),
            new Wildfire.Core.FireSimChange(0, AddHeat: 1), "scope-test");
        internal void Transfer(Action action) => Call(_resources, "TransferInventory", action);
        internal void Capture(Action action) => _resources.GetType().GetMethod("CaptureAtRest")!
            .MakeGenericMethod(typeof(int)).Invoke(_resources, [new Func<int>(() => { action(); return 1; })]);
        internal void Reset() => Call(_resources, "ResetForWorldLoad");
        internal void Attach() => Call(_resources, "Attach", Simulator);
        internal void Invalidate() => Call(_resources, "InvalidateAfterLifecycleFailure");
        internal void SaveAdmission() => Call(_runtime, "Save", new object?[] { null });
        private object Proxy(string name, Func<MethodInfo, object?[], object?> method) => NativePersistenceProxy.Create(M(name), method);
        private Type M(string name) => _native.LoadMod().GetType("Wildfire.Timberborn." + name)!;
        private object New(string name, params object?[] args) => Activator.CreateInstance(M(name), args)!;
        private static void Set(object target, string name, object? value) => target.GetType().GetField(name, Flags)!.SetValue(target, value);
        private static object? Call(object target, string name, params object?[] args) => target.GetType().GetMethod(name, Flags)!.Invoke(target, args);
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    }
}
