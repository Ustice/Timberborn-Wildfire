using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeConstructionStartupTests
{
    [Fact]
    public void OnlyAnUnpublishedFreshWorldCanBuildWithoutItsFirstFireObservation()
    {
        var mod = NativeManagedTestContext.ProxyContracts.LoadMod();
        Type Type(string name) => mod.GetType("Wildfire.Timberborn.Runtime." + name)!;
        var runtime = RuntimeHelpers.GetUninitializedObject(Type("TimberbornFireRuntime"));
        var persistence = Activator.CreateInstance(Type("TimberbornRuntimePersistence"))!;
        var initialization = Activator.CreateInstance(Type("TimberbornRuntimeInitialization"))!;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        void Set(string field, object? value) => runtime.GetType().GetField(field, flags)!.SetValue(runtime, value);
        bool Allowed() => (bool)runtime.GetType().GetProperty("CanBuildBeforeInitialFireField", flags)!.GetValue(runtime)!;
        void Load(Func<string?> read) => persistence.GetType().GetMethod("Load")!.Invoke(persistence, [read]);
        Set("_persistence", persistence);
        Set("<Initialization>k__BackingField", initialization);

        Load(() => null);
        Assert.True(Allowed());
        Set("_fireSystem", RuntimeHelpers.GetUninitializedObject(Type("TimberbornFireSystem")));
        Assert.False(Allowed()); // A running world's lost observation must still hold construction, even before its first save.
        Set("_fireSystem", null);
        Load(() => "WF\t1");
        Assert.False(Allowed());
        persistence.GetType().GetMethod("ReleaseRestoredSnapshot")!.Invoke(persistence, null);
        Assert.False(Allowed());
        Load(() => "invalid");
        Assert.False(Allowed());
        Load(() => throw new IOException("unreadable"));
        Assert.False(Allowed());
        Load(() => null);
        initialization.GetType().GetMethod("Fail")!.Invoke(initialization, [new InvalidOperationException("initialization failed")]);
        Assert.False(Allowed());
    }
}
