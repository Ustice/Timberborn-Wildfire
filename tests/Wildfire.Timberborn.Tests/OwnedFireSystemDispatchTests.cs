using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Theory]
    [InlineData(nameof(OwnedSessionAloneReleasesTheSimulator))]
    [InlineData(nameof(StandaloneSystemStillReleasesTheSimulator))]
    [InlineData(nameof(MalformedIgnitionCannotPreventSaves))]
    [InlineData(nameof(DeferredHeatSurvivesControllerAttachmentAndCommitsWithWaterOnce))]
    [InlineData(nameof(FireSystemPublishesOwnedDamageAndPaidWaterAtTheSavedTick))]
    [InlineData(nameof(FireSystemCannotBypassDeferredMaterialWithAnExplicitResourceStep))]
    [InlineData(nameof(FireSystemPresentationFailureInvalidatesCompletedOwnedDispatch))]
    public void OwnedFireSystemContract(string method) => contracts.Run(method);

    private static TimberbornFireSystem OwnedSystem(RuntimeFixture f, TimberbornFireDeltaConsumerSinks? sinks = null)
    {
        var system = TimberbornFireSystem.CreateOwned(f.Session.Simulator,
            () => f.Session.AdvanceRuntimeNativeWorld(f.Resources, (_, ids) => f.ObserveLifecycle(ids)),
            NullTimberbornFireLogSink.Instance, sinks ?? TimberbornFireDeltaConsumerSinks.Null);
        system.HostDispatch = f.Resources;
        return system;
    }

    private static void OwnedSessionAloneReleasesTheSimulator()
    {
        using var f = new RuntimeFixture();
        var simulator = f.Session.Simulator;
        var system = OwnedSystem(f);
        system.PrepareNativeInputs = () => throw new Exception("Disposed system cannot prepare inputs");
        system.Dispose();
        Assert.Equal(0, simulator.Disposals);
        Assert.Null(system.Simulator);
        Assert.Null(system.HostDispatch);
        Assert.Null(system.PrepareNativeInputs);
        Assert.Throws<InvalidOperationException>(() => system.Tick());
        Assert.NotNull(f.Save());
        f.Session.Dispose();
        system.Dispose();
        Assert.Equal(1, simulator.Disposals);
    }

    private static void StandaloneSystemStillReleasesTheSimulator()
    {
        using var f = new RuntimeFixture();
        var simulator = new RetiredDetachmentSimulatorFixture(f.Session.Simulator.CaptureSnapshot());
        var system = new TimberbornFireSystem(simulator);
        system.Dispose();
        system.Dispose();
        Assert.Equal(1, simulator.Disposals);
    }

    private static void FireSystemPublishesOwnedDamageAndPaidWaterAtTheSavedTick()
    {
        using var f = new RuntimeFixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5)); f.Step();
        using var system = OwnedSystem(f);
        Assert.Equal(1u, system.LastTick);
        f.AddBuilding(); f.Water.Pending = true;
        system.RegisterChange(new(3, SetFuel: 4));
        f.Resources.ExcludeSavesDuringDispatch(() => Assert.Equal(2u, system.Tick().Tick));
        Assert.Equal(1, f.Water.Commits); Assert.Equal(2u, system.LastTick);
        Assert.Equal(1, system.LastDeltaConsumerSummary.BurnDamageTotalDamageApplied);
        Assert.Equal(1, system.LastDeltaConsumerSummary.BurnDamageAppliedTargetCount);
        Assert.Equal(0, system.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(2, f.Session.Simulator.Simulations);
        f.Resources.ThrowIfSaveUnsafe();
        Assert.NotNull(f.Save());
    }

    private static void FireSystemCannotBypassDeferredMaterialWithAnExplicitResourceStep()
    {
        using var f = new RuntimeFixture(); using var system = OwnedSystem(f);
        f.AddBuilding(); f.Water.Pending = true; f.Session.Simulator.MaterialHandoffCapacity = 0;
        system.RegisterChange(new(3, AddHeat: 1));
        f.Resources.ExcludeSavesDuringDispatch(() =>
        {
            var error = Assert.Throws<FireSimStepInputException>(() => system.Tick());
            Assert.Equal(FireSimStepInputOutcome.NotApplied, error.Outcome);
            Assert.Throws<InvalidOperationException>(() => system.TickResourceStep(() => throw new Exception("Must not execute")));
        });
        Assert.Equal(0u, system.LastTick); Assert.Equal(1, system.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(0, f.Water.Commits); Assert.Equal(0, f.Session.Simulator.Simulations);
        f.Resources.ThrowIfSaveUnsafe();
        f.Session.Simulator.MaterialHandoffCapacity = Grid.CellCount;
        f.Resources.ExcludeSavesDuringDispatch(() => Assert.Equal(1u, system.Tick().Tick));
        Assert.Equal(1, f.Water.Commits); Assert.Equal(0, system.RegisteredChangeCountSinceLastDispatch);
    }

    private static void DeferredHeatSurvivesControllerAttachmentAndCommitsWithWaterOnce()
    {
        using var f = new RuntimeFixture();
        using var system = OwnedSystem(f);
        var simulator = f.Session.Simulator;
        var heat = new FireSimChange(4, SetHeat: 15);
        system.SustainedIgnition.DurationTicks = 2;
        system.RegisterSustainedIgnitionChanges([heat], "burn_tool");
        f.Resources.ExcludeSavesDuringDispatch(() => system.Tick());
        Assert.Null(system.ActiveQa);

        f.AddBuilding();
        f.Water.Pending = true;
        simulator.MaterialHandoffCapacity = 0;
        f.Resources.ExcludeSavesDuringDispatch(() =>
        {
            var failure = Assert.Throws<FireSimStepInputException>(() => system.Tick());
            Assert.Equal(FireSimStepInputOutcome.NotApplied, failure.Outcome);
        });
        Assert.Equal(heat, Assert.Single(f.Save().OwnedMaterial!.CaptureSimulation().PendingChanges));
        Assert.Equal(0, f.Water.Commits);

        // A probe attaches between deferral and retry. It must neither claim
        // the user's queued heat as trial evidence nor replay it a second time.
        var probe = system.Qa;
        simulator.MaterialHandoffCapacity = Grid.CellCount;
        f.Resources.ExcludeSavesDuringDispatch(() => system.Tick());
        Assert.Single(simulator.AppliedChanges, change => change == heat);
        Assert.Equal(1, f.Water.Commits);
        Assert.Empty(f.Save().OwnedMaterial!.CaptureSimulation().PendingChanges);
        simulator.AppliedChanges = [];
        f.Resources.ExcludeSavesDuringDispatch(() => system.Tick());
        Assert.DoesNotContain(heat, simulator.AppliedChanges);
        Assert.Equal(1, f.Water.Commits);
        Assert.Equal(0, probe.BurnDurationProofState.SustainedHeatAppliedTicks);
    }

    private static void FireSystemPresentationFailureInvalidatesCompletedOwnedDispatch()
    {
        using var f = new RuntimeFixture(); using var system = OwnedSystem(f, new(debugVisualSink: new OwnedThrowingDebug()));
        system.RegisterChange(new(3, SetFuel: 5)); f.Water.Pending = true;
        Assert.Throws<IOException>(() => f.Resources.ExcludeSavesDuringDispatch(() => system.Tick()));
        Assert.Equal(1, f.Water.Commits); Assert.Equal(1, f.Session.Simulator.Simulations);
        Assert.True(f.Resources.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(() => f.Save());
        Assert.Throws<InvalidOperationException>(() => system.Tick());
    }

    private sealed class OwnedThrowingDebug : ITimberbornFireDebugVisualSink
    {
        public void UpdateDebugVisualState(TimberbornFireDebugVisualCellState state) => throw new IOException("Presentation after owned commit");
    }

    private static void MalformedIgnitionCannotPreventSaves()
    {
        using var f = new RuntimeFixture();
        using var system = OwnedSystem(f);
        system.RegisterChange(new(3, SetFuel: 4));
        var invalid = new FireSimChange(3, Ignite: true, SetWater: 0);
        Assert.Throws<ArgumentException>(() => system.RegisterChange(invalid));
        Assert.Throws<ArgumentException>(() =>
            system.RegisterSustainedIgnitionChanges([new(2, AddHeat: 2), invalid], "probe"));
        Assert.Equal(1, system.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(new FireSimChange(3, SetFuel: 4), Assert.Single(f.Session.Simulator.CaptureSnapshot().PendingChanges));
        f.Resources.ExcludeSavesDuringDispatch(() => Assert.Equal(1u, system.Tick().Tick));
        f.Resources.ThrowIfSaveUnsafe();
    }
}
