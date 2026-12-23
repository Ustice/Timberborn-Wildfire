using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Timberborn.Qa;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeQaRuntimeCommandsTests
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    [Theory]
    [InlineData("Diagnostics")]
    [InlineData("Development")]
    public void SettlementAdvertisesOnlyAvailableCommandsInProtocolOrder(string access)
    {
        var runtime = NativeRuntimeSettingsTests.CreateRuntime(_ => 0);
        var bridge = CreateBridge(runtime, access, settlement: true);
        object Execute(string text) => bridge.GetType().GetMethod("Execute")!.Invoke(bridge, [text])!;
        string[] diagnostics = ["help", "qa-ash-cell", "qa-borrowed-duty-status", "qa-readiness",
            "qa-save-status", "qa-soil-moisture-range", "status"];
        string[] changes = ["qa-adjust-inventory", "qa-ash-water-stimulus", "qa-building-burnout-stimulus",
            "qa-burn-duration-stimulus", "qa-delta-stimulus", "qa-fire-preset", "qa-stored-material-stimulus",
            "qa-water-suppression-stimulus"];
        string[] controls = ["qa-borrowed-duty-arm", "qa-borrowed-duty-cancel", "qa-borrowed-duty-source",
            "qa-borrowed-duty-water", "qa-game-speed", "qa-save-copy"];
        var help = Execute("help");
        var names = Read<IReadOnlyList<string>>(help, "KnownCommands");
        if (access == "Diagnostics")
        {
            Assert.Equal(diagnostics, names);
            foreach (var name in changes.Concat(controls))
                Assert.Equal("qa_mutations_disabled", Read<string>(Execute(name), "Message"));
            return;
        }

        Assert.Equal(diagnostics.Concat(changes).Concat(controls).Order(StringComparer.OrdinalIgnoreCase), names);
        Assert.EndsWith("QA-only simulator change commands: " + string.Join(",", changes) + ".",
            Read<string>(help, "Message"));
        foreach (var name in changes)
            Assert.Equal("wildfire_disabled", Read<string>(Execute(name), "Message"));
    }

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
        Assert.Null(runtime.GetType().GetMethod("SynchronizeCurrentTick", Hidden)!.Invoke(runtime, null));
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

    [Fact]
    public void PresetSelectionBeforeWorldLoadChangesOnlyTheEnabledDevelopmentSession()
    {
        int enabled = 1;
        var runtime = NativeRuntimeSettingsTests.CreateRuntime(key =>
            key == WildfireReleaseSettings.WildfireEnabledKey ? enabled : 1);
        var bridge = CreateBridge(runtime, "Development");
        object Execute(string text) => bridge.GetType().GetMethod("Execute")!.Invoke(bridge, [text])!;
        object Status() => Read<object>(Execute("status"), "State");

        var selected = Execute("qa-fire-preset HARSH");
        Assert.True(Read<bool>(selected, "Success"), Read<string>(selected, "Message"));
        Assert.Equal("selected_fire_sim_preset_name=harsh_ignition=9_water_ignition_penalty=1",
            Read<string>(selected, "Message"));
        Assert.Equal("harsh", Read<string>(Read<object>(selected, "State"), "FireSimPresetName"));
        Assert.Equal(9u, Read<uint>(Status(), "FireSimPresetIgnitionPoint"));

        Assert.False(Read<bool>(Execute("qa-fire-preset raw=1"), "Success"));
        enabled = 0;
        Assert.Equal("wildfire_disabled", Read<string>(Execute("qa-fire-preset default"), "Message"));
        Assert.Equal("harsh", Read<string>(Status(), "FireSimPresetName"));

        enabled = 1;
        Assert.True(Read<bool>(Execute("qa-fire-preset slow-reactable"), "Success"));
        Assert.Equal(96, Read<int>(Status(), "SustainedIgnitionDispatchTicks"));

        bridge = CreateBridge(NativeRuntimeSettingsTests.CreateRuntime(_ => 1), "Diagnostics");
        Assert.Equal("qa_mutations_disabled", Read<string>(Execute("qa-fire-preset harsh"), "Message"));
        Assert.Equal("default", Read<string>(Status(), "FireSimPresetName"));
    }

    [Fact]
    public void NativeChangesReadOnlyTheEnabledSwitchBeforeBuildingTheirReply()
    {
        var reads = new List<string>();
        int enabled = 1;
        var runtime = NativeRuntimeSettingsTests.CreateRuntime(key =>
        {
            reads.Add(key);
            return key == WildfireReleaseSettings.WildfireEnabledKey ? enabled : 1;
        });
        var bridge = CreateBridge(runtime, "Development");
        object Execute(string text) => bridge.GetType().GetMethod("Execute")!.Invoke(bridge, [text])!;
        Execute("status");
        var reportReads = reads.ToArray();
        reads.Clear();

        // A valid command reaches the native handler. Even a world that is still
        // loading must return a current report with the refusal.
        var unavailable = Execute("qa-adjust-inventory all-consequences");
        Assert.Contains("unavailable until", Read<string>(unavailable, "Message"));
        Assert.True(Read<bool>(Read<object>(unavailable, "State"), "WildfireEnabled"));
        Assert.Equal([WildfireReleaseSettings.WildfireEnabledKey, .. reportReads], reads);

        enabled = 0;
        reads.Clear();
        var disabled = Execute("qa-adjust-inventory all-consequences");
        Assert.Equal("wildfire_disabled", Read<string>(disabled, "Message"));
        Assert.False(Read<bool>(Read<object>(disabled, "State"), "WildfireEnabled"));
        Assert.Single(reads, key => key == WildfireReleaseSettings.VisualIntensityPercentKey);
    }

    [Fact]
    public void CommandHostUsesLiveAccessAndClearsProfilingWithoutAFileTransport()
    {
        var runtime = NativeRuntimeSettingsTests.CreateRuntime(_ => 0);
        var host = CreateHost(runtime);
        var type = host.GetType();
        object Execute(string command) =>
            Read<object>(type.GetMethod("Dispatch", Hidden)!.Invoke(host, [command])!, "Result");
        var access = TimberbornQaCommandPolicy.FromProcessArguments(Environment.GetCommandLineArgs());
        bool diagnostics = access == TimberbornQaCommandAccess.Diagnostics;

        Assert.False(Read<bool>(Read<object>(Execute("status"), "State"), "WildfireEnabled"));
        Assert.Equal(diagnostics ? "qa_mutations_disabled" : "wildfire_disabled",
            Read<string>(Execute("qa-delta-stimulus"), "Message"));
        Assert.Contains("profile_state=capturing", Read<string>(Execute("qa-frame-profile\tstart 5"), "Message"));
        type.GetMethod("Update", Hidden)!.Invoke(host, null);
        type.GetMethod("Unload", Hidden)!.Invoke(host, null);
        Assert.Contains("profile_state=idle", Read<string>(Execute("qa-frame-profile status"), "Message"));
    }

    private static T Read<T>(object instance, string name) =>
        (T)instance.GetType().GetProperty(name)!.GetValue(instance)!;

    private static object CreateHost(object runtime)
    {
        var assembly = runtime.GetType().Assembly;
        Type Qa(string name) => assembly.GetType("Wildfire.Timberborn.Qa." + name)!;
        var constructor = Qa("TimberbornQaCommandHost").GetConstructors(Hidden).Single();
        object Empty(string name) => Qa(name).GetField("Instance")!.GetValue(null)!;
        var session = RuntimeHelpers.GetUninitializedObject(Qa("TimberbornQaSession"));
        object?[] args = [CreateAdapter(runtime), Empty("NullTimberbornQaSoilMoistureMapProbe"),
            Empty("NullTimberbornQaCommandLogSink"), null, session];
        // The development build also wires two optional world probes.
        return constructor.Invoke(constructor.GetParameters().Length == args.Length ? args : [.. args, null, null]);
    }

    private static object CreateBridge(object runtime, string access, bool settlement = false)
    {
        var adapter = CreateAdapter(runtime);
        Type Qa(string name) => adapter.GetType().Assembly.GetType("Wildfire.Timberborn.Qa." + name)!;
        object Empty(string name) => Qa(name).GetField("Instance")!.GetValue(null)!;
        // Help and denied requests must not touch the native services.
        var soil = settlement ? RuntimeHelpers.GetUninitializedObject(Qa("TimberbornQaSoilMoistureMapProbe"))
            : Empty("NullTimberbornQaSoilMoistureMapProbe");
        var duty = settlement ? RuntimeHelpers.GetUninitializedObject(
            adapter.GetType().Assembly.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyQaApi")!) : null;
        var session = settlement ? RuntimeHelpers.GetUninitializedObject(Qa("TimberbornQaSession")) : null;
        return adapter.GetType().GetMethod("CreateBridge", Hidden)!.Invoke(adapter,
            [soil, Empty("NullTimberbornQaCommandLogSink"),
                Enum.Parse(Qa("TimberbornQaCommandAccess"), access), duty, session])!;
    }

    private static object CreateAdapter(object runtime)
    {
        // Use the native adapter's load context, without starting Unity or creating a world.
        var type = runtime.GetType();
        Type Qa(string name) => type.Assembly.GetType("Wildfire.Timberborn.Qa." + name)!;
        FieldInfo Field(string name) => type.GetField(name, Hidden)!;
        void Initialize(string name) => Field(name).SetValue(runtime, Activator.CreateInstance(Field(name).FieldType));
        Initialize("<Initialization>k__BackingField");
        Initialize("_fireSimParameterPresetState");
        var report = Field("_compatibilityReport");
        report.SetValue(runtime, report.FieldType.GetField("Placeholder")!.GetValue(null));
        var constructor = Qa("TimberbornQaRuntimeCommands").GetConstructors().Single();
        var selection = RuntimeHelpers.GetUninitializedObject(constructor.GetParameters()[1].ParameterType);
        var presets = Field("_fireSimParameterPresetState").GetValue(runtime);
        var adapter = constructor.Invoke([runtime, selection, null, null, null, presets, null]);
        // Successful preset changes log before the simulator exists. Keep Unity out of the fixture.
        var sink = type.Assembly.GetType("Wildfire.Timberborn.Runtime.NullTimberbornFireLogSink")!;
        adapter.GetType().GetField("_logSink", Hidden)!.SetValue(adapter, sink.GetField("Instance")!.GetValue(null));
        return adapter;
    }
}
