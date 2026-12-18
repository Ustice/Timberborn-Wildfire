using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Theory]
    [InlineData(nameof(MalformedIgnitionCannotPreventSaves))]
    [InlineData(nameof(FireSystemPublishesOwnedDamageAndPaidWaterAtTheSavedTick))]
    [InlineData(nameof(FireSystemCannotBypassDeferredMaterialWithAnExplicitResourceStep))]
    [InlineData(nameof(FireSystemPresentationFailureInvalidatesCompletedOwnedDispatch))]
    public void OwnedFireSystemContract(string method)
    {
        using var native = new NativeManagedTestContext(); native.LoadMod();
        var assembly = native.LoadFromAssemblyPath(typeof(OwnedWorldAdvancementTests).Assembly.Location);
        assembly.GetType(typeof(OwnedWorldAdvancementTests).FullName!)!
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
    }

    private static TimberbornFireSystem OwnedSystem(RuntimeFixture f, TimberbornFireDeltaConsumerSinks? sinks = null)
    {
        var system = TimberbornFireSystem.CreateOwned(f.Session.Simulator,
            () => f.Session.AdvanceRuntimeNativeWorld(f.Resources, (_, ids) => f.ObserveLifecycle(ids)),
            NullTimberbornFireLogSink.Instance, sinks ?? TimberbornFireDeltaConsumerSinks.Null);
        system.HostDispatch = f.Resources;
        return system;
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
