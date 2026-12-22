using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeRuntimeSettingsTests
{
    private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;

    [Fact]
    public void WorkerChecksSeeChangesImmediatelyWithoutReadingOtherSettings()
    {
        var reads = new List<string>();
        int enabled = 1;
        var runtime = CreateRuntime(key => { reads.Add(key); return enabled; });
        bool Read() => (bool)runtime.GetType().GetMethod("IsWildfireEnabled", Instance)!.Invoke(runtime, null)!;
        Assert.True(Read());
        enabled = 0;
        Assert.False(Read());
        Assert.Equal(2, reads.Count);
        Assert.All(reads, key => Assert.Equal(WildfireReleaseSettings.WildfireEnabledKey, key));
    }

    internal static object CreateRuntime(Func<string, int> read)
    {
        var mod = NativeManagedTestContext.ProxyContracts.LoadMod();
        var settings = CreateSettings(read);
        var type = mod.GetType("Wildfire.Timberborn.Runtime.TimberbornFireRuntime")!;
        var runtime = RuntimeHelpers.GetUninitializedObject(type);
        type.GetField("_releaseSettings", Instance)!.SetValue(runtime, settings);
        return runtime;
    }

    internal static object CreateSettings(Func<string, int> read)
    {
        var mod = NativeManagedTestContext.ProxyContracts.LoadMod();
        Type Setting(string name) => mod.GetType("Wildfire.Timberborn.Settings." + name)!;
        var valid = Setting("WildfireReleaseSettingReadResult").GetMethod("Valid")!;
        var store = NativePersistenceProxy.Create(Setting("IWildfireReleaseSettingsStore"), (method, args) =>
            method.Name switch
            {
                "get_SourceName" => "fixture",
                "ReadInt32" => valid.Invoke(null, [read((string)args[0]!), null]),
                _ => throw new NotSupportedException(method.Name)
            });
        return Activator.CreateInstance(Setting("WildfireReleaseSettings"), store)!;
    }
}
