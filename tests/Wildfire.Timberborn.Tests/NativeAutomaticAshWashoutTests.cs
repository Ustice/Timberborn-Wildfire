using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAutomaticAshWashoutTests
{
    [Fact]
    public void AReloadDoesNotRepeatAnActivePlumeWarning()
    {
        var warning = new Wildfire.Timberborn.Ash.AshRunoffWarning();
        warning.Record(new(42, 1, 1, 1), 1, .02f);
        Assert.Equal(42, warning.Complete(uint.MaxValue - 3));
        var restored = new Wildfire.Timberborn.Ash.AshRunoffWarning(warning.LastDoseTick);
        restored.Record(new(43, 1, 1, 1), 1, .02f);
        Assert.Null(restored.Complete(2));
        restored.Record(new(44, 1, 1, 1), 1, .02f);
        Assert.Equal(44, restored.Complete(122));
    }

    [Fact]
    public void NoWarningForCleanAshFailedRemovalOrAlreadySaturatedWater()
    {
        var warning = new Wildfire.Timberborn.Ash.AshRunoffWarning();
        var clean = warning.Record(new(42, 1, 1, 0), 3, 0);
        var dry = warning.Record(new(43, 1, 0, 1), 2, 0);
        var saturated = warning.Record(new(44, 1, 1, 1), 1, 0);
        Assert.Equal(1, clean.CleanAshWashedCellCount);
        Assert.Equal(1, dry.NoOpCellCount);
        Assert.Equal(1, saturated.TaintedAshWashedCellCount);
        Assert.Equal(1, saturated.WaterTaintAttemptCount);
        Assert.Equal(0, saturated.WaterTaintSuccessCount);
        Assert.Null(warning.Complete(5));
    }

    [Fact]
    public void EachNewPlumeFocusesItsFirstActualDoseAfterDispatch()
    {
        var warning = new Wildfire.Timberborn.Ash.AshRunoffWarning();
        var first = warning.Record(new(42, 1, 1, 1), 3, .003f);
        Assert.Equal(1, first.WaterTaintSuccessCount);
        warning.Record(new(43, 1, 1, 7), 2, .02f);
        Assert.Equal(42, warning.Complete(5));
        Assert.Null(warning.Complete(6));
        warning.Record(new(44, 1, 1, 7), 1, .02f);
        Assert.Null(warning.Complete(124));
        warning.Record(new(45, 1, 1, 7), 1, .02f);
        Assert.Null(warning.Complete(126));
        warning.Record(new(46, 1, 1, 7), 1, .02f);
        Assert.Equal(46, warning.Complete(246));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void BusyNativeWaterDefersBeforeWorldReadsAndNeverForcesABarrier(bool starting, bool finished)
    {
        var native = NativeManagedTestContext.ProxyContracts;
        var mod = native.LoadMod();
        var runtime = RuntimeHelpers.GetUninitializedObject(mod.GetType("Wildfire.Timberborn.Runtime.TimberbornFireRuntime")!);
        var resources = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
        var water = NativePersistenceProxy.Create(native.LoadNative("Timberborn.WaterSystem")
            .GetType("Timberborn.WaterSystem.IThreadSafeWaterMap")!, (method, _) => throw new Exception("Unexpected water read: " + method.Name));
        var ticks = NativePersistenceProxy.Create(native.LoadNative("Timberborn.TickSystem")
            .GetType("Timberborn.TickSystem.ITickableSingletonService")!, (method, _) => method.Name switch
            {
                "get_IsStartingParallelTick" => starting,
                "get_ParalleTicklIsFinished" => finished,
                _ => throw new Exception("Unexpected tick control: " + method.Name),
            });
        var producer = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.TimberbornNativeAshWashout")!,
            [runtime, water, null, ticks, resources, null, null])!;
        var contract = mod.GetType("Wildfire.Timberborn.Resources.INativeAshWashoutProducer")!;
        Assert.False((bool)contract.GetMethod("TryPrepareWashout")!.Invoke(producer, [null, null])!);
        resources.GetType().GetMethod("ThrowIfSaveUnsafe")!.Invoke(resources, null);
    }
}
