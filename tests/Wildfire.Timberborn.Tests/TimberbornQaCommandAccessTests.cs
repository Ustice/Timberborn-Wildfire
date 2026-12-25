namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public void PublicBridgeDistinguishesMissingRequiredArgumentsFromUnavailableCommands()
    {
        var state = new RecordingStateProvider(TimberbornQaCommandState.Placeholder);
        var log = new RecordingLogSink();
        Assert.Throws<ArgumentNullException>("deltaStimulus",
            () => new TimberbornQaCommandBridge(state, deltaStimulus: null!, log));

        var bridge = new TimberbornQaCommandBridge(state, NullTimberbornQaDeltaStimulus.Instance, log);
        Assert.Equal("Unknown command 'qa-delta-stimulus'.", bridge.Execute("qa-delta-stimulus").Message);
        Assert.Equal("qa_mutations_disabled", bridge.Execute("qa-borrowed-duty-arm").Message);
        Assert.Equal(0, state.CallCount);
        Assert.Equal("borrowed_duty_unsupported", bridge.Execute("qa-borrowed-duty-status").Message);
        Assert.Equal(["help", "qa-readiness", "status"], bridge.KnownCommands);
    }

    [Theory]
    [InlineData("qa-delta-stimulus")]
    [InlineData("qa-building-burnout-stimulus")]
    [InlineData("qa-water-suppression-stimulus selected")]
    [InlineData("qa-ash-water-stimulus")]
    [InlineData("qa-burn-duration-stimulus")]
    [InlineData("qa-fire-preset harsh")]
    [InlineData("qa-adjust-inventory all-consequences")]
    [InlineData("qa-stored-material-stimulus all")]
    [InlineData("  QA-ADJUST-INVENTORY   stored-materials  ")]
    public void ReleaseDefaultRejectsMutationsBeforeAnyRuntimeCall(string command)
    {
        RecordingStateProvider state = new(TimberbornQaCommandState.Placeholder);
        RecordingDeltaStimulus delta = new(default!);
        RecordingBuildingBurnoutStimulus burnout = new(default!);
        RecordingWaterSuppressionStimulus water = new(default!);
        RecordingBurnDurationStimulus duration = new(default!);
        RecordingFireSimParameterPresetSelector preset = new();
        RecordingSoilMoistureMapProbe soil = new(default!);
        RecordingLogSink log = new();
        RecordingAshCellProbe ash = new(default!);
        RecordingAshWaterStimulus ashWater = new(default!);
        RecordingInventoryAdjuster inventory = new(default!);
        RecordingStoredMaterialStimulus stored = new(default!);
        TimberbornQaCommandBridge bridge = new(
            state, delta, burnout, water, duration, preset, soil, log,
            ash, ashWater, inventory, stored);

        TimberbornQaCommandResult result = bridge.Execute(command);

        output.WriteLine(result.ResultToken);
        Assert.False(result.Success);
        Assert.Equal("qa_mutations_disabled", result.Message);
        Assert.Equal("diagnostics", bridge.AccessMode);
        Assert.Equal(["help", "qa-ash-cell", "qa-readiness", "qa-soil-moisture-range", "status"], result.KnownCommands);
        Assert.Contains(result.ResultToken, log.WarningMessages);
        Assert.Equal(0, state.CallCount);
        Assert.Equal(0, delta.CallCount);
        Assert.Equal(0, burnout.CallCount);
        Assert.Equal(0, water.CallCount);
        Assert.Empty(duration.Targets);
        Assert.Empty(preset.PresetNames);
        Assert.Equal(0, soil.CallCount);
        Assert.Empty(ash.CellIndices);
        Assert.Empty(ashWater.Targets);
        Assert.Empty(inventory.Profiles);
        Assert.Empty(stored.Targets);
    }

    [Fact]
    public void DevelopmentChecksArgumentShapeBeforeConsultingTheDisabledWorld()
    {
        var state = new RecordingStateProvider(TimberbornQaCommandState.Placeholder with { WildfireEnabled = false });
        var delta = new RecordingDeltaStimulus(default!);
        var burnout = new RecordingBuildingBurnoutStimulus(default!);
        var bridge = new TimberbornQaCommandBridge(state, delta, burnout, new RecordingLogSink(),
            TimberbornQaCommandAccess.Development);

        Assert.Contains("does not accept arguments", bridge.Execute("qa-delta-stimulus tree extra").Message);
        Assert.Contains("does not accept arguments", bridge.Execute("qa-building-burnout-stimulus tree").Message);
        Assert.Equal(0, state.CallCount);

        Assert.Equal("wildfire_disabled", bridge.Execute("  QA-DELTA-STIMULUS   TREE ").Message);
        Assert.Equal("wildfire_disabled", bridge.Execute("qa-delta-stimulus").Message);
        Assert.Equal(2, state.CallCount);
        Assert.Equal(0, delta.CallCount);
        Assert.Equal(0, burnout.CallCount);
    }

    [Theory]
    [InlineData("qa-ash-water-stimulus", "target: clean or tainted")]
    [InlineData("qa-burn-duration-stimulus", "target: low, medium, or high")]
    [InlineData("qa-fire-preset", "preset: default, natural-ignition-test, slow-reactable, harsh, wildfire, conservative, high-threshold-high-bonus")]
    [InlineData("QA-ADJUST-INVENTORY unknown", "profile: stored-materials, persistence-matrix, all-consequences")]
    [InlineData("qa-stored-material-stimulus unknown", "target: explosive, contaminated, all")]
    public void UsageRepliesFollowPreflightAndKeepTheRegisteredCommandName(string input, string expected)
    {
        var state = new RecordingStateProvider(TimberbornQaCommandState.Placeholder);
        var log = new RecordingLogSink();
        var handlers = new QaCommandHandlers
        {
            AshWater = new RecordingAshWaterStimulus(default!),
            Duration = new RecordingBurnDurationStimulus(default!),
            Preset = new RecordingFireSimParameterPresetSelector(),
            Inventory = new RecordingInventoryAdjuster(default!),
            StoredMaterial = new RecordingStoredMaterialStimulus(default!),
        };
        var bridge = new TimberbornQaCommandBridge(state, log, TimberbornQaCommandAccess.Development, handlers);
        var result = bridge.Execute(input);

        string name = input.Split(' ')[0].ToLowerInvariant();
        Assert.False(result.Success);
        Assert.Equal(name, result.Command);
        Assert.Equal($"Command '{name}' requires one {expected}.", result.Message);
        Assert.Equal(2, state.CallCount);
        Assert.Contains(result.ResultToken, log.InfoMessages);
        Assert.Empty(log.WarningMessages);

        var disabled = new RecordingStateProvider(TimberbornQaCommandState.Placeholder with { WildfireEnabled = false });
        bridge = new TimberbornQaCommandBridge(disabled, log, TimberbornQaCommandAccess.Development, handlers);
        Assert.Equal("wildfire_disabled", bridge.Execute(input).Message);
        Assert.Equal(1, disabled.CallCount);
    }

    [Theory]
    [InlineData("help")]
    [InlineData("status")]
    [InlineData("qa-readiness")]
    public void ReleaseDefaultKeepsIntentionalDiagnosticsAvailable(string command)
    {
        RecordingStateProvider state = new(TimberbornQaCommandState.Placeholder);
        TimberbornQaCommandBridge bridge = new(state, new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute(command);

        Assert.True(result.Success);
        Assert.Equal(1, state.CallCount);
        if (command == "help")
        {
            Assert.Contains("command_access=diagnostics", result.Message);
        }
    }

    [Theory]
    [InlineData("--wildfire-enable-qa-mutations", TimberbornQaCommandAccess.Development)]
    [InlineData("--wildfire-enable-qa-mutations=false", TimberbornQaCommandAccess.Diagnostics)]
    [InlineData("--WILDFIRE-ENABLE-QA-MUTATIONS", TimberbornQaCommandAccess.Diagnostics)]
    [InlineData("prefix--wildfire-enable-qa-mutations", TimberbornQaCommandAccess.Diagnostics)]
    [InlineData("--wildfire-enable-qa-mutations extra", TimberbornQaCommandAccess.Diagnostics)]
    public void DevelopmentAccessRequiresExactProcessArgument(string argument, TimberbornQaCommandAccess expected)
    {
        Assert.Equal(expected, TimberbornQaCommandPolicy.FromProcessArguments(["Timberborn", argument], TimberbornQaCommandAccess.Diagnostics));
    }

    [Fact]
    public void MissingOptInAndUnclassifiedFixtureCommandsFailClosed()
    {
        Assert.Equal(TimberbornQaCommandAccess.Diagnostics, TimberbornQaCommandPolicy.FromProcessArguments([], TimberbornQaCommandAccess.Diagnostics));
        Assert.False(TimberbornQaCommandPolicy.CanExecute(TimberbornQaCommandAccess.Diagnostics, "qa-fixture-readiness"));
        Assert.False(TimberbornQaCommandPolicy.CanExecute((TimberbornQaCommandAccess)42, "qa-adjust-inventory"));
    }

    [Fact]
    public void NoArgumentsUseTheCompiledBuildDefault()
    {
        // Optional arguments and constants are baked into the test caller.
        // Also inspect the loaded DLL when running against an extracted ZIP.
        var field = typeof(TimberbornQaCommandPolicy).GetField(nameof(TimberbornQaCommandPolicy.BuildDefault))!;
        var actual = (TimberbornQaCommandAccess)(int)field.GetRawConstantValue()!;
        Assert.Equal(actual, TimberbornQaCommandPolicy.FromProcessArguments([]));
#if WILDFIRE_TEST_PLAYER
        Assert.Equal(TimberbornQaCommandAccess.Diagnostics, actual);
        Assert.False(TimberbornStepLog.Enabled);
#endif
    }

    [Theory]
    [InlineData(TimberbornQaCommandAccess.Development)]
    [InlineData(TimberbornQaCommandAccess.Diagnostics)]
    public void ExplicitDisableOverridesBothBuildDefaultAndEnableArgument(TimberbornQaCommandAccess buildDefault)
    {
        Assert.Equal(TimberbornQaCommandAccess.Diagnostics, TimberbornQaCommandPolicy.FromProcessArguments(
            [TimberbornQaCommandPolicy.DevelopmentArgument, TimberbornQaCommandPolicy.DiagnosticsArgument], buildDefault));
        Assert.Equal(buildDefault, TimberbornQaCommandPolicy.FromProcessArguments(
            ["--wildfire-disable-qa-mutations=false"], buildDefault));
    }
}
