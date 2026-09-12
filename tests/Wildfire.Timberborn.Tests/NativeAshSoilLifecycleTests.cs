using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshSoilLifecycleTests
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Fact]
    public void NormalBuildBindsPostLoadWithoutDiscoveringADuplicateParallelSingleton()
    {
        var mod = NativeManagedTestContext.ProxyContracts.LoadMod();
        Assert.NotNull(mod.GetType("Wildfire.Timberborn.Ash.TimberbornNativeAshSoilConfigurator"));
        var type = mod.GetType("Wildfire.Timberborn.Ash.TimberbornNativeAshSoil")!;
        Assert.Contains(type.GetInterfaces(), item => item.Name == "IPostLoadableSingleton");
        Assert.Contains(type.GetInterfaces(), item => item.Name == "IUnloadableSingleton");
        Assert.DoesNotContain(type.GetInterfaces(), item => item.Name == "IParallelTickableSingleton");
    }

    [Fact]
    public void RuntimeRegistrationRejectsDuplicatesAndUnloadClearsOnlyItsOwnSource()
    {
        var mod = NativeManagedTestContext.ProxyContracts.LoadMod();
        var runtime = RuntimeHelpers.GetUninitializedObject(mod.GetType("Wildfire.Timberborn.Runtime.TimberbornFireRuntime")!);
        var sourceType = mod.GetType("Wildfire.Timberborn.Ash.TimberbornNativeAshSoil")!;
        var first = Activator.CreateInstance(sourceType, runtime, null, null, null, null)!;
        var second = Activator.CreateInstance(sourceType, runtime, null, null, null, null)!;
        Call(runtime, "RegisterNativeAshSoil", first);
        Assert.Throws<TargetInvocationException>(() => Call(runtime, "RegisterNativeAshSoil", second));
        Call(second, "Unload");
        Assert.Same(first, runtime.GetType().GetField("_nativeAshSoil", Flags)!.GetValue(runtime));
        sourceType.GetField("<LastSourceCount>k__BackingField", Flags)!.SetValue(first, 3);
        var summary = sourceType.GetProperty("Summary", Flags)!.GetValue(first)!;
        Assert.Equal(0, summary.GetType().GetProperty("AppliedCellCount")!.GetValue(summary));
        Assert.Equal("SourceScheduled", summary.GetType().GetProperty("Outcome")!.GetValue(summary)!.ToString());
        Call(first, "Unload");
        Assert.Null(runtime.GetType().GetField("_nativeAshSoil", Flags)!.GetValue(runtime));
        Call(runtime, "RegisterNativeAshSoil", second);
        Assert.Same(second, runtime.GetType().GetField("_nativeAshSoil", Flags)!.GetValue(runtime));
    }

    private static object? Call(object owner, string name, params object[] args) =>
        owner.GetType().GetMethod(name, Flags)!.Invoke(owner, args);
}
