using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeQaRuntimeCommandsTests
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    [Theory]
    [InlineData("Diagnostics", "qa_mutations_disabled")]
    [InlineData("Development", "wildfire_disabled")]
    public void CommandsBeforeWorldLoadRespectAccessAndReadCurrentSettings(string access, string refusal)
    {
        int enabled = 1;
        var runtime = NativeRuntimeSettingsTests.CreateRuntime(key =>
            key == WildfireReleaseSettings.WildfireEnabledKey ? enabled : 1);
        var bridge = CreateBridge(runtime, access);
        object Execute(string text) => bridge.GetType().GetMethod("Execute")!.Invoke(bridge, [text])!;
        var status = Execute("status");
        var state = Read<object>(status, "State");
        Assert.False(Read<bool>(state, "IsSimulatorIntegrated"));
        Assert.True(Read<bool>(state, "WildfireEnabled"));
        var commands = Read<IReadOnlyList<string>>(status, "KnownCommands");
        Assert.Contains("qa-ash-cell", commands);
        Assert.Equal(access == "Development", commands.Contains("qa-delta-stimulus"));

        enabled = 0;
        Assert.False(Read<bool>(Read<object>(Execute("status"), "State"), "WildfireEnabled"));
        var denied = Execute("qa-delta-stimulus");
        Assert.False(Read<bool>(denied, "Success"));
        Assert.Equal(refusal, Read<string>(denied, "Message"));
        Assert.Null(runtime.GetType().GetMethod("SynchronizeSaveTick", Hidden)!.Invoke(runtime, null));
    }

    [Theory]
    [InlineData("qa-adjust-inventory all-consequences",
        "QA inventory adjustment is unavailable until the Timberborn fire runtime is initialized.")]
    [InlineData("qa-building-burnout-stimulus",
        "QA building burnout stimulus requires a Timberborn pausable building target provider.")]
    public void WorldCommandsCheckAccessBeforeLookingForNativeTargets(string command, string unavailable)
    {
        string Refusal(string access)
        {
            var runtime = NativeRuntimeSettingsTests.CreateRuntime(_ => 1);
            var bridge = CreateBridge(runtime, access);
            var result = bridge.GetType().GetMethod("Execute")!.Invoke(bridge, [command])!;
            Assert.False(Read<bool>(result, "Success"));
            return Read<string>(result, "Message");
        }

        Assert.Equal("qa_mutations_disabled", Refusal("Diagnostics"));
        Assert.Equal(unavailable, Refusal("Development"));
    }

    private static T Read<T>(object instance, string name) =>
        (T)instance.GetType().GetProperty(name)!.GetValue(instance)!;

    private static object CreateBridge(object runtime, string access)
    {
        // Use the native adapter's load context, without starting Unity or creating a world.
        var type = runtime.GetType();
        Type Qa(string name) => type.Assembly.GetType("Wildfire.Timberborn.Qa." + name)!;
        object Empty(string name) => Qa(name).GetField("Instance")!.GetValue(null)!;
        FieldInfo Field(string name) => type.GetField(name, Hidden)!;
        void Initialize(string name) => Field(name).SetValue(runtime, Activator.CreateInstance(Field(name).FieldType));
        Initialize("<Initialization>k__BackingField");
        Initialize("_fireSimParameterPresetState");
        var report = Field("_compatibilityReport");
        report.SetValue(runtime, report.FieldType.GetField("Placeholder")!.GetValue(null));
        var constructor = Qa("TimberbornQaRuntimeCommands").GetConstructors().Single();
        var selection = RuntimeHelpers.GetUninitializedObject(constructor.GetParameters()[1].ParameterType);
        var adapter = constructor.Invoke([runtime, selection, null, null, null, Field("_fireSimParameterPresetState").GetValue(runtime)]);
        return adapter.GetType().GetMethod("CreateBridge", Hidden)!.Invoke(adapter,
            [Empty("NullTimberbornQaSoilMoistureMapProbe"), Empty("NullTimberbornQaCommandLogSink"),
                Enum.Parse(Qa("TimberbornQaCommandAccess"), access), null, null])!;
    }
}
