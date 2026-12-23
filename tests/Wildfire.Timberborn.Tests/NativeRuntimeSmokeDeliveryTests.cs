using System.Linq.Expressions;
using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

public sealed partial class NativeRuntimeIncompleteDispatchTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void RestoredSmokeOwnsOnlyItsBonusAcrossChokingAndRelease(bool recovery, bool failCallback)
    {
        var before = new NativeSmokeDeliveryFixture();
        before.Add(A, worker: true);
        before.AddSpeed(A, .2f);
        // The eighth dose at tick 24 escalates coughing to choking.
        uint nextTick = recovery ? 25u : 24u;
        for (uint tick = 3; tick < nextTick; tick++) before.Dispatch(tick, true, A);

        var runtime = new Fixture(synchronizationAlreadyComplete: false);
        var smoke = new NativeSmokeDeliveryFixture();
        smoke.Add(A, worker: true);
        smoke.AddSpeed(A, .2f);
        runtime.ConfigureSmoke(smoke, !recovery, A);
        runtime.ResumeSmoke(before, nextTick);
        Assert.Equal(before.History(), smoke.History());
        Assert.Equal(recovery ? .3f : .6f, smoke.Speed(A), 5);
        smoke.AddSpeed(A, .125f); // Another bonus changes while Wildfire owns its contribution.
        int warnings = 0;
        runtime.OnAlert(() => warnings++);

        if (failCallback)
        {
            var cause = new InvalidOperationException("after the native bonus write");
            smoke.OnBonus(A, () => throw cause);
            Assert.Same(cause, Assert.Throws<TargetInvocationException>(runtime.Dispatch).GetBaseException());
            Assert.True(runtime.Poisoned);
            Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
            Assert.Throws<TargetInvocationException>(runtime.Dispatch);
            Assert.Equal((int)nextTick, runtime.Simulator.Swaps);
            Assert.Equal(before.History(), smoke.History());
            Assert.Equal(0, warnings);
        }
        else
        {
            runtime.Dispatch();
            Assert.False(runtime.Poisoned);
            Assert.IsType<ArgumentNullException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
            var state = Assert.Single(smoke.History());
            Assert.Equal(!recovery, Get(state, "IsExposed"));
            Assert.Equal(recovery ? 7 : 8, Get(state, "ConsecutiveExposedSamples"));
            Assert.Equal(recovery ? 0 : 1, warnings);
        }

        Assert.Equal(recovery ? 1.325f : .425f, smoke.Speed(A), 5);
        Call(smoke.Dispatcher, "Clear");
        Assert.Equal(1.325f, smoke.Speed(A), 5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeSmokeCallbackFailureBlocksRealRuntimeSaveAndContinuation(bool warningAlsoFails)
    {
        var runtime = new Fixture(synchronizationAlreadyComplete: true) { FailWarnings = warningAlsoFails };
        var smoke = new NativeSmokeDeliveryFixture(); smoke.Add(A); smoke.Add(B);
        var cause = new InvalidOperationException("native second actor callback");
        smoke.OnToggle(B, () =>
        {
            Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
            throw cause;
        });
        runtime.ConfigureSmoke(smoke, true, A, B);
        var error = Assert.Throws<TargetInvocationException>(runtime.Dispatch);
        Assert.Same(cause, error.GetBaseException());
        Assert.True(runtime.Poisoned); Assert.True(smoke.Active(A)); Assert.True(smoke.Active(B));
        Assert.Equal(A, Get(Assert.Single(smoke.History()), "BeaverId"));
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
        Assert.Throws<TargetInvocationException>(runtime.Dispatch); Assert.Equal(1, runtime.Simulator.Swaps);
    }

    [Fact]
    public void NativeRecoveryCallbackFailureBlocksRuntimeSaveWithPriorExposedHistoryRetained()
    {
        var runtime = new Fixture(synchronizationAlreadyComplete: true);
        var smoke = new NativeSmokeDeliveryFixture(); smoke.Add(A); smoke.Dispatch(0, true, A);
        var cause = new InvalidOperationException("native recovery callback"); smoke.OnToggle(A, () => throw cause);
        runtime.ConfigureSmoke(smoke, false, A);
        Assert.Same(cause, Assert.Throws<TargetInvocationException>(runtime.Dispatch).GetBaseException());
        Assert.False(smoke.Active(A)); Assert.Equal(true, Get(Assert.Single(smoke.History()), "IsExposed"));
        Assert.True(runtime.Poisoned);
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingResidentLeavesCompletedReactionsSaveable(bool completedPrefix)
    {
        var runtime = new Fixture(synchronizationAlreadyComplete: true);
        var smoke = new NativeSmokeDeliveryFixture();
        if (completedPrefix) smoke.Add(A);
        runtime.ConfigureSmoke(smoke, true, completedPrefix ? [A, B] : [B]);
        runtime.Dispatch();
        Assert.False(runtime.Poisoned);
        Assert.Equal(completedPrefix ? 1 : 0, smoke.History().Length);
        Assert.Equal(1, Get(Get(smoke.Dispatcher, "Counters")!, "UnsupportedDecisions"));
        if (completedPrefix) { Assert.True(smoke.Active(A)); Assert.Equal(A, Get(smoke.History()[0], "BeaverId")); }
        Assert.IsType<ArgumentNullException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void FinalSmokeObservationFailureKeepsCompletedNativeStateSaveable(bool playerAlert, bool warningAlsoFails)
    {
        var runtime = new Fixture(synchronizationAlreadyComplete: true) { FailWarnings = warningAlsoFails };
        var smoke = new NativeSmokeDeliveryFixture(); smoke.Add(A);
        var cause = new IOException("final observation");
        if (!playerAlert) smoke.OnLog = _ => throw cause;
        runtime.ConfigureSmoke(smoke, true, A);
        if (playerAlert) runtime.ThrowPlayerAlert(cause);
        runtime.Dispatch();
        if (playerAlert)
            Assert.Equal(("Wildfire.Smoke.Coughing", 0), Assert.Single(runtime.Alerts));
        Assert.False(runtime.Poisoned); Assert.True(smoke.Active(A)); Assert.Single(smoke.History());
        Assert.IsType<ArgumentNullException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SmokeReactionReachesStatusThenWarningThenAudioBeforeSave(bool audioFails)
    {
        var runtime = new Fixture(synchronizationAlreadyComplete: true);
        var smoke = new NativeSmokeDeliveryFixture();
        smoke.Add(A);
        var order = new List<string>();
        smoke.OnToggle(A, () => order.Add("status"));
        runtime.ConfigureSmoke(smoke, true, A);
        runtime.OnAlert(() => order.Add("warning"));
        object? heard = null;
        runtime.OnCough(position =>
        {
            heard = position;
            order.Add("audio");
            if (audioFails) throw new IOException("audio unavailable");
        });

        runtime.Dispatch();

        Assert.Equal(["status", "warning", "audio"], order);
        Assert.NotNull(heard);
        Assert.Equal(.5f, GetField(heard, "x"));
        Assert.Equal(.45f, GetField(heard, "y"));
        Assert.Equal(.5f, GetField(heard, "z"));
        Assert.True(smoke.Active(A));
        Assert.Single(smoke.History());
        Assert.False(runtime.Poisoned);
        Assert.IsType<ArgumentNullException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
        Assert.Equal(audioFails, runtime.Warnings.Any(message => message.Contains("beaver_field_behavior_dispatch_failed")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecoveryAndCooldownDoNotRepeatTheWarningOrCough(bool stillExposed)
    {
        var runtime = new Fixture(synchronizationAlreadyComplete: true);
        var smoke = new NativeSmokeDeliveryFixture();
        smoke.Add(A);
        smoke.Dispatch(0, true, A);
        runtime.ConfigureSmoke(smoke, stillExposed, A);
        var calls = new List<string>();
        runtime.OnAlert(() => calls.Add("warning"));
        runtime.OnCough(_ => calls.Add("audio"));

        runtime.Dispatch();

        Assert.Empty(calls);
        Assert.Equal(stillExposed, smoke.Active(A));
        Assert.False(runtime.Poisoned);
    }

    [Fact]
    public void DeathBeforeDeliveryLeavesAllSixtyFourReactionsAndTheirFeedbackAvailable()
    {
        var runtime = new Fixture(synchronizationAlreadyComplete: true);
        var smoke = new NativeSmokeDeliveryFixture();
        var ids = Enumerable.Range(1, 65).Select(i => $"00000000-0000-0000-0000-{i:D12}").ToArray();
        foreach (var id in ids) smoke.Add(id, worker: true);
        smoke.OnToggle(A, () => Set(smoke.Characters[B], "<Alive>k__BackingField", false));
        runtime.ConfigureSmoke(smoke, true, ids);
        int alerts = 0, coughs = 0;
        runtime.OnAlert(() => alerts++);
        runtime.OnCough(_ => coughs++);

        runtime.Dispatch();

        Assert.False(runtime.Poisoned);
        Assert.Equal(64, smoke.History().Length);
        Assert.False(smoke.Active(B));
        Assert.Equal(1f, smoke.Speed(B));
        Assert.Equal(.5f, smoke.Speed(ids[^1]));
        Assert.Equal(1, alerts);
        Assert.Equal(64, coughs);
        Assert.IsType<ArgumentNullException>(Assert.Throws<TargetInvocationException>(runtime.SaveAdmission).InnerException);
    }

    private sealed partial class Fixture
    {
        internal readonly List<(string, int)> Alerts = new();

        internal void OnCough(Action<object> hear)
        {
            // The native Vector3 belongs to the fixture's assembly load context.
            var signal = _runtime.GetType().GetEvent("Cough", Flags)!;
            var handler = signal.EventHandlerType!;
            var position = Expression.Parameter(handler.GenericTypeArguments.Single());
            var call = Expression.Invoke(Expression.Constant(hear), Expression.Convert(position, typeof(object)));
            signal.GetAddMethod(true)!.Invoke(_runtime, [Expression.Lambda(handler, call, position).Compile()]);
        }

        internal void OnAlert(Action notify) => Set(_runtime, "_playerFireAlerts",
            New("Alerts.TimberbornPlayerFireAlertSink",
                Proxy("Alerts.ITimberbornPlayerNotificationSink", (_, _) => { notify(); return null; }),
                GetField(_runtime, "_logSink"), 1u));

        internal void ThrowPlayerAlert(Exception cause) => Set(_runtime, "_playerFireAlerts",
            New("Alerts.TimberbornPlayerFireAlertSink",
                Proxy("Alerts.ITimberbornPlayerNotificationSink", (_, args) =>
                {
                    var alert = args[0]!;
                    Alerts.Add(((string)Get(alert, "Message")!, (int)Get(alert, "FocusCellIndex")!));
                    throw cause;
                }),
                Proxy("Runtime.ITimberbornFireLogSink", (_, _) => throw cause), 1u));

        internal void ResumeSmoke(NativeSmokeDeliveryFixture before, uint nextTick)
        {
            // Advance the scripted field to the checkpoint. As in the first-tick
            // fixture, ash is already synchronized for the dispatch under test.
            for (uint tick = 1; tick < nextTick; tick++) Simulator.Tick();
            Set(GetField(_runtime, "_ashFieldSynchronizer")!, "_lastSyncTick", nextTick);
            Call(GetField(_runtime, "_residents")!, "RestoreSmoke", Call(before.Dispatcher, "CaptureState"));
        }

        internal void ConfigureSmoke(NativeSmokeDeliveryFixture smoke, bool exposed, params string[] ids)
        {
            Array positions = Array.CreateInstance(M("Beavers.TimberbornBeaverPositionSample"), ids.Length);
            for (int i = 0; i < ids.Length; i++) positions.SetValue(Record("Beavers.TimberbornBeaverPositionSample",
                new() { ["BeaverId"] = ids[i] }), i);
            object positionSnapshot = M("Beavers.TimberbornBeaverPositionSnapshot").GetMethod("Available")!.Invoke(null, [positions])!;
            var provider = Proxy("Beavers.ITimberbornBeaverPositionProvider", (_, _) => positionSnapshot);
            Array samples = Array.CreateInstance(M("Visuals.TimberbornGpuVisualFieldSample"), 1);
            samples.SetValue(Record("Visuals.TimberbornGpuVisualFieldSample", new() { ["Smoke"] = exposed ? .3f : 0f }), 0);
            var visual = Proxy("Visuals.ITimberbornGpuVisualFieldSurface", (method, _) => method.Name switch
            {
                "get_State" => Record("Visuals.TimberbornGpuVisualFieldSurfaceState", new() { ["IsBound"] = true }),
                "InspectCells" => samples,
                _ => throw new NotSupportedException(method.Name),
            });
            Set(_runtime, "_residents", smoke.CreateResidents(provider, visual, GetField(_runtime, "_logSink")!));
        }
    }
}
