using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAutomaticAshWashoutTests
{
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
            [runtime, water, null, ticks, resources])!;
        var contract = mod.GetType("Wildfire.Timberborn.Resources.INativeAshWashoutProducer")!;
        Assert.False((bool)contract.GetMethod("TryPrepareWashout")!.Invoke(producer, [null, null])!);
        resources.GetType().GetMethod("ThrowIfSaveUnsafe")!.Invoke(resources, null);
    }
}
