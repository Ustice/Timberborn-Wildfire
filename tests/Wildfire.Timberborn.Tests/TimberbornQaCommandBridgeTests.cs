using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Fact]
    public void ExecuteStatusReturnsStateProviderValuesAndLogsResult()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            Width: 12,
            Height: 8,
            Depth: 3,
            TickCount: 42,
            QueuedChangeCount: 5,
            LastDeltaCount: 7);
        RecordingStateProvider stateProvider = new(state);
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(stateProvider, logSink);

        TimberbornQaCommandResult result = bridge.Execute("status");

        Assert.True(result.Success);
        Assert.Equal("status", result.Command);
        Assert.Equal("success", result.Status);
        Assert.Equal(state, result.State);
        Assert.Equal(1, stateProvider.CallCount);
        Assert.Contains("wildfire_command_request command=status", logSink.InfoMessages);
        Assert.Contains(result.ResultToken, logSink.InfoMessages);
    }

    [Fact]
    public void EmptyCommandNormalizesToStatus()
    {
        RecordingStateProvider stateProvider = new(TimberbornQaCommandState.Placeholder);
        TimberbornQaCommandBridge bridge = new(stateProvider, new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("   ");

        Assert.True(result.Success);
        Assert.Equal("status", result.Command);
        Assert.Equal(1, stateProvider.CallCount);
    }

    [Fact]
    public void NullCommandFailsAndLogsResultWithoutQueryingStateProvider()
    {
        RecordingStateProvider stateProvider = new(TimberbornQaCommandState.Placeholder);
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(stateProvider, logSink);

        TimberbornQaCommandResult result = bridge.Execute(null);

        Assert.False(result.Success);
        Assert.Equal("null", result.Command);
        Assert.Equal("failure", result.Status);
        Assert.Equal(TimberbornQaCommandState.Placeholder, result.State);
        Assert.Equal(0, stateProvider.CallCount);
        Assert.Contains("Command text is required.", result.Message);
        Assert.Contains("wildfire_command_request command=null", logSink.InfoMessages);
        Assert.Contains(result.ResultToken, logSink.WarningMessages);
    }

    [Fact]
    public void CommandNormalizationUsesFirstTokenAndIgnoresCase()
    {
        TimberbornQaCommandState state = new(IsSimulatorIntegrated: true, TickCount: 3);
        RecordingStateProvider stateProvider = new(state);
        TimberbornQaCommandBridge bridge = new(stateProvider, new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("  STATUS   extra-ignored  ");

        Assert.True(result.Success);
        Assert.Equal("status", result.Command);
        Assert.Equal(state, result.State);
    }

    [Fact]
    public void ExecuteHelpReturnsReadOnlyCommandList()
    {
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(TimberbornQaCommandState.Placeholder),
            new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("help");

        Assert.True(result.Success);
        Assert.Equal("help", result.Command);
        Assert.Equal(["help", "qa-readiness", "status"], result.KnownCommands);
        Assert.Contains("read-only", result.Message);
        Assert.Contains("qa-readiness", result.Message);
    }

    [Fact]
    public void DefaultConstructionKeepsQaDeltaStimulusRejectedAsUnknown()
    {
        RecordingStateProvider stateProvider = new(TimberbornQaCommandState.Placeholder);
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(stateProvider, logSink);

        TimberbornQaCommandResult result = bridge.Execute("qa-delta-stimulus");

        Assert.False(result.Success);
        Assert.Equal("qa-delta-stimulus", result.Command);
        Assert.Equal(["help", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal(0, stateProvider.CallCount);
        Assert.Contains("Unknown command 'qa-delta-stimulus'.", result.Message);
        Assert.Contains(result.ResultToken, logSink.WarningMessages);
    }

    [Fact]
    public void AshCellCommandReturnsReadOnlySimulatorCellState()
    {
        TimberbornQaCommandState state = new(IsSimulatorIntegrated: true, TickCount: 12);
        RecordingAshCellProbe ashCellProbe = new(new TimberbornQaAshCellProbeResult(
            CellIndex: 42,
            IsValid: true,
            X: 2,
            Y: 3,
            Z: 1,
            PackedTransport: new WildfireTransportFieldState(
                Steam: 0,
                Smoke: 0,
                SmokeContamination: 0,
                Ash: 1,
                AshContamination: 0,
                Source: false).Pack(),
            Steam: 0,
            Smoke: 0,
            SmokeContamination: 0,
            Ash: 1,
            AshContamination: 0,
            Source: false,
            ReadModelPresent: true,
            ReadModelStrength: 1,
            ReadModelQuality: WildfireAshQuality.Fertile.ToString()));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(state),
            ashCellProbe,
            new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("qa-ash-cell 42");

        Assert.True(result.Success);
        Assert.Equal("qa-ash-cell", result.Command);
        Assert.Equal(["help", "qa-ash-cell", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal([42], ashCellProbe.CellIndices);
        Assert.Contains("ash_cell_cell_index=42", result.Message);
        Assert.Contains("ash=1", result.Message);
        Assert.Contains("read_model_present=true", result.Message);
    }

    [Fact]
    public void AshCellCommandRejectsMissingCellIndexWithoutMutatingSimulator()
    {
        RecordingAshCellProbe ashCellProbe = new(new TimberbornQaAshCellProbeResult(
            CellIndex: 0,
            IsValid: false,
            X: null,
            Y: null,
            Z: null,
            PackedTransport: null,
            Steam: null,
            Smoke: null,
            SmokeContamination: null,
            Ash: null,
            AshContamination: null,
            Source: false,
            ReadModelPresent: false,
            ReadModelStrength: null,
            ReadModelQuality: null));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(new TimberbornQaCommandState(IsSimulatorIntegrated: true)),
            ashCellProbe,
            new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("qa-ash-cell");

        Assert.False(result.Success);
        Assert.Empty(ashCellProbe.CellIndices);
        Assert.Contains("requires one non-negative cell index", result.Message);
    }

    [Fact]
    public void InventoryAdjustCommandStocksKnownProfileAndReportsCounts()
    {
        TimberbornQaCommandState state = new(IsSimulatorIntegrated: true, TickCount: 12);
        RecordingInventoryAdjuster inventoryAdjuster = new(new TimberbornQaInventoryAdjustmentResult(
            Profile: TimberbornQaInventoryAdjustmentProfiles.AllConsequences,
            TargetsScanned: 4,
            TargetsAdjusted: 4,
            ExplosivesAdded: 12,
            BadwaterAdded: 12,
            FertileAshAdded: 12,
            LogsAdded: 12));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(state),
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            new RecordingLogSink(),
            inventoryAdjuster: inventoryAdjuster,
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-adjust-inventory all-consequences");

        Assert.True(result.Success);
        Assert.Equal("qa-adjust-inventory", result.Command);
        Assert.Equal(["help", "qa-adjust-inventory", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal([TimberbornQaInventoryAdjustmentProfiles.AllConsequences], inventoryAdjuster.Profiles);
        Assert.Contains("adjusted_inventory_profile=all-consequences", result.Message);
        Assert.Contains("targets_scanned=4", result.Message);
        Assert.Contains("explosives_added=12", result.Message);
        Assert.Contains("badwater_added=12", result.Message);
        Assert.Contains("fertile_ash_added=12", result.Message);
        Assert.Contains("logs_added=12", result.Message);
    }

    [Fact]
    public void InventoryAdjustCommandRejectsUnknownProfileWithoutMutatingInventory()
    {
        RecordingInventoryAdjuster inventoryAdjuster = new(new TimberbornQaInventoryAdjustmentResult(
            Profile: TimberbornQaInventoryAdjustmentProfiles.StoredMaterials,
            TargetsScanned: 1,
            TargetsAdjusted: 1,
            ExplosivesAdded: 12,
            BadwaterAdded: 0,
            FertileAshAdded: 0,
            LogsAdded: 0));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(new TimberbornQaCommandState(IsSimulatorIntegrated: true)),
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            new RecordingLogSink(),
            inventoryAdjuster: inventoryAdjuster,
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-adjust-inventory unknown");

        Assert.False(result.Success);
        Assert.Empty(inventoryAdjuster.Profiles);
        Assert.Contains("requires one profile", result.Message);
    }

    [Fact]
    public void StoredMaterialStimulusCommandQueuesStockedTargetAndReportsEvidenceFields()
    {
        TimberbornQaCommandState state = new(IsSimulatorIntegrated: true, TickCount: 12, QueuedChangeCount: 2);
        RecordingStoredMaterialStimulus storedMaterialStimulus = new(new TimberbornQaStoredMaterialStimulusResult(
            TimberbornQaStoredMaterialStimulusTargets.AllTargets,
            SetHeat: 15,
            QueuedHeatChangeCount: 4,
            Targets:
            [
                new TimberbornQaStoredMaterialStimulusQueuedTarget(
                    "stockpile:123",
                    "UndergroundPile.Folktails(Clone)",
                    "Explosives",
                    StockBefore: 12,
                    CellIndex: 91,
                    X: 3,
                    Y: 4,
                    Z: 2,
                    QueuedHeatChangeCount: 2),
                new TimberbornQaStoredMaterialStimulusQueuedTarget(
                    "stockpile:456",
                    "SmallTank.Folktails(Clone)",
                    "Badwater",
                    StockBefore: 12,
                    CellIndex: 92,
                    X: 4,
                    Y: 4,
                    Z: 2,
                    QueuedHeatChangeCount: 2),
            ]));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(state),
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            new RecordingLogSink(),
            storedMaterialStimulus: storedMaterialStimulus,
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-stored-material-stimulus all");

        Assert.True(result.Success);
        Assert.Equal("qa-stored-material-stimulus", result.Command);
        Assert.Equal(["help", "qa-readiness", "qa-stored-material-stimulus", "status"], result.KnownCommands);
        Assert.Equal([TimberbornQaStoredMaterialStimulusTargets.AllTargets], storedMaterialStimulus.Targets);
        Assert.Contains("target=all", result.Message);
        Assert.Contains("target_count=2", result.Message);
        Assert.Contains("target_key=stockpile:123", result.Message);
        Assert.Contains("target_spec_id=UndergroundPile.Folktails(Clone)", result.Message);
        Assert.Contains("target_good_id=Explosives", result.Message);
        Assert.Contains("target_stock_before=12", result.Message);
        Assert.Contains("target_index=91", result.Message);
        Assert.Contains("target_x=3", result.Message);
        Assert.Contains("target_y=4", result.Message);
        Assert.Contains("target_z=2", result.Message);
        Assert.Contains("target_keys=stockpile:123|stockpile:456", result.Message);
        Assert.Contains("target_good_ids=Explosives|Badwater", result.Message);
        Assert.Contains("set_heat=15", result.Message);
        Assert.Contains("queued_heat_changes=4", result.Message);
        Assert.Contains("queued_changes=2", result.ResultToken);
    }

    [Fact]
    public void StoredMaterialStimulusCommandRejectsUnknownTargetWithoutQueuing()
    {
        RecordingStoredMaterialStimulus storedMaterialStimulus = new(new TimberbornQaStoredMaterialStimulusResult(
            TimberbornQaStoredMaterialStimulusTargets.Explosive,
            SetHeat: 15,
            QueuedHeatChangeCount: 1,
            Targets: []));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(new TimberbornQaCommandState(IsSimulatorIntegrated: true)),
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            new RecordingLogSink(),
            storedMaterialStimulus: storedMaterialStimulus,
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-stored-material-stimulus ordinary-storage");

        Assert.False(result.Success);
        Assert.Empty(storedMaterialStimulus.Targets);
        Assert.Contains("requires one target", result.Message);
    }

    [Fact]
    public void LiveStimulusBindingExpandsAllowlistAndHelpMessage()
    {
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(TimberbornQaCommandState.Placeholder),
            new RecordingDeltaStimulus(
                new TimberbornQaDeltaStimulusResult(TimberbornQaFieldTargetSelectors.Default, 0, 0, 0, 0, WildfireMaterialClass.Tree, 1u, 1, 15, 1)),
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("help");

        Assert.True(result.Success);
        Assert.Equal(["help", "qa-delta-stimulus", "qa-readiness", "status"], result.KnownCommands);
        Assert.Contains("qa-delta-stimulus", result.Message);
        Assert.Contains("QA-only simulator change", result.Message);
    }

    [Fact]
    public void BuildingBurnoutStimulusBindingExpandsAllowlistAndHelpMessage()
    {
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(TimberbornQaCommandState.Placeholder),
            NullTimberbornQaDeltaStimulus.Instance,
            new RecordingBuildingBurnoutStimulus(
                new TimberbornQaBuildingBurnoutStimulusResult(0, 0, 0, 0, 1, 15, 0, 2)),
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("help");

        Assert.True(result.Success);
        Assert.Equal(["help", "qa-building-burnout-stimulus", "qa-readiness", "status"], result.KnownCommands);
        Assert.Contains("qa-building-burnout-stimulus", result.Message);
        Assert.Contains("QA-only simulator change", result.Message);
    }

    [Fact]
    public void WaterSuppressionStimulusBindingExpandsAllowlistAndHelpMessage()
    {
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(TimberbornQaCommandState.Placeholder),
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            new RecordingWaterSuppressionStimulus(
                new TimberbornQaWaterSuppressionStimulusResult(TimberbornQaFieldTargetSelectors.Default, 0, 0, 0, 0, WildfireMaterialClass.Tree, 1u, 1, 3, 1)),
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("help");

        Assert.True(result.Success);
        Assert.Equal(["help", "qa-readiness", "qa-water-suppression-stimulus", "status"], result.KnownCommands);
        Assert.Contains("qa-water-suppression-stimulus", result.Message);
        Assert.Contains("QA-only simulator change", result.Message);
    }

    [Fact]
    public void BurnDurationStimulusBindingExpandsAllowlistAndHelpMessage()
    {
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(TimberbornQaCommandState.Placeholder),
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            new RecordingBurnDurationStimulus(
                new TimberbornQaBurnDurationStimulusResult(
                    "medium",
                    0,
                    0,
                    0,
                    0,
                    WildfireMaterialClass.Tree,
                    1u,
                    1,
                    9,
                    15,
                    64,
                    12,
                    12)),
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("help");

        Assert.True(result.Success);
        Assert.Equal(["help", "qa-burn-duration-stimulus", "qa-readiness", "status"], result.KnownCommands);
        Assert.Contains("qa-burn-duration-stimulus", result.Message);
        Assert.Contains("QA-only simulator change", result.Message);
    }

    [Fact]
    public void FirePresetBindingExpandsAllowlistAndHelpMessage()
    {
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(TimberbornQaCommandState.Placeholder),
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            new RecordingFireSimParameterPresetSelector(),
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("help");

        Assert.True(result.Success);
        Assert.Equal(["help", "qa-fire-preset", "qa-readiness", "status"], result.KnownCommands);
        Assert.Contains("qa-fire-preset", result.Message);
        Assert.Contains("QA-only simulator change", result.Message);
    }

    [Fact]
    public void SoilMoistureRangeBindingExpandsAllowlistAsReadOnlyAndReportsRange()
    {
        TimberbornQaSoilMoistureRangeResult range = new(
            SampleCount: 12,
            SkippedCount: 2,
            MoistCellCount: 5,
            Min: 0f,
            Max: 7.25f,
            Average: 2.5f,
            MinX: 1,
            MinY: 2,
            MinZ: 3,
            MaxX: 4,
            MaxY: 5,
            MaxZ: 6);
        RecordingSoilMoistureMapProbe probe = new(range);
        RecordingStateProvider stateProvider = new(
            new TimberbornQaCommandState(IsSimulatorIntegrated: true, WildfireEnabled: false));
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            probe,
            new RecordingLogSink());

        TimberbornQaCommandResult help = bridge.Execute("help");
        TimberbornQaCommandResult result = bridge.Execute("qa-soil-moisture-range");

        Assert.True(help.Success);
        Assert.Equal(["help", "qa-readiness", "qa-soil-moisture-range", "status"], help.KnownCommands);
        Assert.Contains("read-only", help.Message);
        Assert.True(result.Success);
        Assert.Equal("qa-soil-moisture-range", result.Command);
        Assert.Equal(1, probe.CallCount);
        Assert.Contains("soil_moisture_range_samples=12", result.Message);
        Assert.Contains("skipped=2", result.Message);
        Assert.Contains("moist_cells=5", result.Message);
        Assert.Contains("min=0", result.Message);
        Assert.Contains("max=7.25", result.Message);
        Assert.Contains("avg=2.5", result.Message);
        Assert.Contains("min_x=1_min_y=2_min_z=3", result.Message);
        Assert.Contains("max_x=4_max_y=5_max_z=6", result.Message);
        Assert.Equal(2, stateProvider.CallCount);
    }

    [Fact]
    public void ExecuteQaFirePresetSelectsNamedPresetWithoutRawParameters()
    {
        RecordingFireSimParameterPresetSelector selector = new();
        RecordingStateProvider stateProvider = new(
            new TimberbornQaCommandState(IsSimulatorIntegrated: true, WildfireEnabled: true));
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            selector,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-fire-preset slow-reactable");

        Assert.True(result.Success);
        Assert.Equal("qa-fire-preset", result.Command);
        Assert.Equal(["help", "qa-fire-preset", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal(["slow-reactable"], selector.PresetNames);
        Assert.Contains("selected_fire_sim_preset_name=slow-reactable", result.Message);
        Assert.Contains("ignition=5", result.Message);
        Assert.Equal(2, stateProvider.CallCount);
    }

    [Fact]
    public void ExecuteQaFirePresetRejectsInvalidNamesBeforeSelectorRuns()
    {
        RecordingFireSimParameterPresetSelector selector = new();
        RecordingStateProvider stateProvider = new(TimberbornQaCommandState.Placeholder);
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            selector,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-fire-preset IgnitionPoint=1");

        Assert.False(result.Success);
        Assert.Equal("failure", result.Status);
        Assert.Contains("does not accept arguments", result.Message);
        Assert.Empty(selector.PresetNames);
        Assert.Equal(0, stateProvider.CallCount);
    }

    [Fact]
    public void ExecuteQaReadinessReturnsLoadedGameReadinessState()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 12,
            Height: 8,
            Depth: 3,
            TickCount: 42,
            QueuedChangeCount: 5,
            LastDeltaCount: 7);
        RecordingStateProvider stateProvider = new(state);
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(stateProvider, logSink);

        TimberbornQaCommandResult result = bridge.Execute("qa-readiness");

        Assert.True(result.Success);
        Assert.Equal("qa-readiness", result.Command);
        Assert.Equal("success", result.Status);
        Assert.Equal(state, result.State);
        Assert.Equal(["help", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal("loaded_game_ready", result.Message);
        Assert.Equal(1, stateProvider.CallCount);
        Assert.Contains("wildfire_command_request command=qa-readiness", logSink.InfoMessages);
        Assert.Contains(result.ResultToken, logSink.InfoMessages);
    }

    [Fact]
    public void QaReadinessTokenIncludesReadinessAndSimulatorFields()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 4,
            Height: 5,
            Depth: 6,
            TickCount: 7,
            QueuedChangeCount: 8,
            LastDeltaCount: 9);
        TimberbornQaCommandBridge bridge = new(new RecordingStateProvider(state), new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("qa-readiness");

        Assert.Contains("wildfire_command_result", result.ResultToken);
        Assert.Contains("command=qa-readiness", result.ResultToken);
        Assert.Contains("success=true", result.ResultToken);
        Assert.Contains("bridge_alive=true", result.ResultToken);
        Assert.Contains("wildfire_enabled=true", result.ResultToken);
        Assert.Contains("runtime_loaded=true", result.ResultToken);
        Assert.Contains("loaded_game_ready=true", result.ResultToken);
        Assert.Contains("simulator_integrated=true", result.ResultToken);
        Assert.Contains("width=4", result.ResultToken);
        Assert.Contains("height=5", result.ResultToken);
        Assert.Contains("depth=6", result.ResultToken);
        Assert.Contains("tick_count=7", result.ResultToken);
        Assert.Contains("queued_changes=8", result.ResultToken);
        Assert.Contains("last_delta_count=9", result.ResultToken);
    }

    [Fact]
    public void QaReadinessReportsDisabledStateAsNotReady()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            WildfireEnabled: false,
            Width: 4,
            Height: 5,
            Depth: 6,
            TickCount: 7,
            QueuedChangeCount: 0,
            LastDeltaCount: 0);
        TimberbornQaCommandBridge bridge = new(new RecordingStateProvider(state), new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("qa-readiness");

        Assert.True(result.Success);
        Assert.Equal("wildfire_disabled", result.Message);
        Assert.False(result.State.IsLoadedGameReady);
        Assert.Contains("wildfire_enabled=false", result.ResultToken);
        Assert.Contains("loaded_game_ready=false", result.ResultToken);
    }

    [Fact]
    public void ExecuteQaDeltaStimulusQueuesBoundStimulusAndReportsTargetFields()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 8,
            Height: 6,
            Depth: 4,
            TickCount: 12,
            QueuedChangeCount: 1,
            LastDeltaCount: 0);
        RecordingStateProvider stateProvider = new(state);
        RecordingDeltaStimulus deltaStimulus = new(
            new TimberbornQaDeltaStimulusResult(
                TimberbornQaFieldTargetSelectors.Default,
                91,
                3,
                4,
                2,
                WildfireMaterialClass.Crop,
                77u,
                498,
                15,
                1,
                TargetSource: "selected_crop_target",
                RegisteredBurnDamageTargetCount: 1,
                RegisteredCropBurnTargetCount: 1,
                RegisteredCropBurnOwnedCellCount: 1,
                SustainedHeatSetCell: 13311,
                SustainedHeatRequestedCycleCount: 12,
                SustainedHeatCompletedCycleCount: 0,
                SustainedHeatRemainingCycleCount: 12,
                SustainedHeatQueuedCycleNumber: 1));
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(stateProvider, deltaStimulus, logSink, access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-delta-stimulus");

        Assert.True(result.Success);
        Assert.Equal("qa-delta-stimulus", result.Command);
        Assert.Equal(["help", "qa-delta-stimulus", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal(1, deltaStimulus.CallCount);
        Assert.Equal([TimberbornQaFieldTargetSelectors.Default], deltaStimulus.TargetSelectors);
        Assert.Equal(2, stateProvider.CallCount);
        Assert.Contains("target_selector=burnable", result.Message);
        Assert.Contains("target_index=91", result.Message);
        Assert.Contains("target_x=3", result.Message);
        Assert.Contains("target_y=4", result.Message);
        Assert.Contains("target_z=2", result.Message);
        Assert.Contains("target_material=Crop", result.Message);
        Assert.Contains("companion_target_id=77", result.Message);
        Assert.Contains("initial_cell=498", result.Message);
        Assert.Contains("set_heat=15", result.Message);
        Assert.Contains("target_source=selected_crop_target", result.Message);
        Assert.Contains("registered_crop_burn_targets=1", result.Message);
        Assert.Contains("sustained_heat_requested_cycles=12", result.Message);
        Assert.Contains("queued_changes=1", result.ResultToken);
        Assert.Contains("tick_count=12", result.ResultToken);
        Assert.Contains("wildfire_command_request command=qa-delta-stimulus", logSink.InfoMessages);
        Assert.Contains(result.ResultToken, logSink.InfoMessages);
    }

    [Fact]
    public void ExecuteQaDeltaStimulusReportsBeaverExposureTargetFields()
    {
        RecordingDeltaStimulus deltaStimulus = new(
            new TimberbornQaDeltaStimulusResult(
                TimberbornQaFieldTargetSelectors.BeaverExposure,
                91,
                3,
                4,
                2,
                WildfireMaterialClass.Unknown,
                0u,
                0,
                15,
                1,
                TargetSource: "beaver_candidate_cell",
                SustainedHeatSetCell: 13311,
                SustainedHeatRequestedCycleCount: 12,
                SustainedHeatCompletedCycleCount: 0,
                SustainedHeatRemainingCycleCount: 12,
                SustainedHeatQueuedCycleNumber: 1,
                BeaverExposureTargetBeaverId: "beaver-1",
                BeaverExposureTargetBeaverX: 3,
                BeaverExposureTargetBeaverY: 4,
                BeaverExposureTargetBeaverZ: 2,
                BeaverExposureTargetCandidateCells: 9,
                BeaverExposureTargetSampledBeavers: 27,
                BeaverExposureTargetSkippedNoPositionApi: 0,
                BeaverExposureTargetSkippedBoundedSampling: 0));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(new TimberbornQaCommandState(IsSimulatorIntegrated: true, WildfireEnabled: true)),
            deltaStimulus,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-delta-stimulus beaver-exposure");

        Assert.True(result.Success);
        Assert.Equal([TimberbornQaFieldTargetSelectors.BeaverExposure], deltaStimulus.TargetSelectors);
        Assert.Contains("target_selector=beaver-exposure", result.Message);
        Assert.Contains("target_source=beaver_candidate_cell", result.Message);
        Assert.Contains("beaver_exposure_target_beaver_id=beaver-1", result.Message);
        Assert.Contains("beaver_exposure_target_beaver_x=3", result.Message);
        Assert.Contains("beaver_exposure_target_beaver_y=4", result.Message);
        Assert.Contains("beaver_exposure_target_beaver_z=2", result.Message);
        Assert.Contains("beaver_exposure_target_candidate_cells=9", result.Message);
        Assert.Contains("beaver_exposure_target_sampled_beavers=27", result.Message);
        Assert.Contains("beaver_exposure_target_skipped_no_position_api=0", result.Message);
        Assert.Contains("beaver_exposure_target_skipped_bounded_sampling=0", result.Message);
    }

    [Fact]
    public void ExecuteQaDeltaStimulusReportsToxicBeaverExposureTargetFields()
    {
        RecordingDeltaStimulus deltaStimulus = new(
            new TimberbornQaDeltaStimulusResult(
                "toxic-beaver-exposure",
                91,
                3,
                4,
                2,
                WildfireMaterialClass.Unknown,
                0u,
                0,
                15,
                3,
                TargetSource: "beaver_candidate_toxic_smoke_cell",
                SustainedHeatSetCell: 13311,
                SustainedHeatRequestedCycleCount: 12,
                SustainedHeatCompletedCycleCount: 0,
                SustainedHeatRemainingCycleCount: 12,
                SustainedHeatQueuedCycleNumber: 1,
                BeaverExposureTargetBeaverId: "beaver-1",
                BeaverExposureTargetBeaverX: 3,
                BeaverExposureTargetBeaverY: 4,
                BeaverExposureTargetBeaverZ: 2,
                BeaverExposureTargetCandidateCells: 3,
                BeaverExposureTargetSampledBeavers: 27,
                BeaverExposureTargetSkippedNoPositionApi: 0,
                BeaverExposureTargetSkippedBoundedSampling: 0,
                SetSmoke: 5,
                SetSmokeContamination: 7,
                QueuedSmokeChangeCount: 3));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(new TimberbornQaCommandState(IsSimulatorIntegrated: true, WildfireEnabled: true)),
            deltaStimulus,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-delta-stimulus toxic-beaver-exposure");

        Assert.True(result.Success);
        Assert.Equal(["toxic-beaver-exposure"], deltaStimulus.TargetSelectors);
        Assert.Contains("target_selector=toxic-beaver-exposure", result.Message);
        Assert.Contains("target_source=beaver_candidate_toxic_smoke_cell", result.Message);
        Assert.Contains("set_smoke=5", result.Message);
        Assert.Contains("set_smoke_contamination=7", result.Message);
        Assert.Contains("queued_smoke_changes=3", result.Message);
        Assert.Contains("beaver_exposure_target_beaver_id=beaver-1", result.Message);
        Assert.Contains("beaver_exposure_target_beaver_x=3", result.Message);
        Assert.Contains("beaver_exposure_target_beaver_y=4", result.Message);
        Assert.Contains("beaver_exposure_target_beaver_z=2", result.Message);
        Assert.Contains("beaver_exposure_target_candidate_cells=3", result.Message);
        Assert.Contains("beaver_exposure_target_sampled_beavers=27", result.Message);
    }

    [Fact]
    public void ExecuteQaDeltaStimulusReportsTaintedAshStimulusFields()
    {
        RecordingDeltaStimulus deltaStimulus = new(
            new TimberbornQaDeltaStimulusResult(
                TimberbornQaFieldTargetSelectors.TaintedAsh,
                91,
                3,
                4,
                2,
                WildfireMaterialClass.Tree,
                77u,
                498,
                SetHeat: 0,
                QueuedHeatChangeCount: 0,
                SetAsh: 3,
                SetAshContamination: 7,
                QueuedAshChangeCount: 1,
                TargetSource: "qa_tainted_ash_field"));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(new TimberbornQaCommandState(IsSimulatorIntegrated: true, WildfireEnabled: true)),
            deltaStimulus,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-delta-stimulus tainted-ash");

        Assert.True(result.Success);
        Assert.Equal([TimberbornQaFieldTargetSelectors.TaintedAsh], deltaStimulus.TargetSelectors);
        Assert.Contains("target_selector=tainted-ash", result.Message);
        Assert.Contains("set_heat=0", result.Message);
        Assert.Contains("set_ash=3", result.Message);
        Assert.Contains("set_ash_contamination=7", result.Message);
        Assert.Contains("queued_heat_changes=0", result.Message);
        Assert.Contains("queued_ash_changes=1", result.Message);
        Assert.Contains("target_source=qa_tainted_ash_field", result.Message);
    }

    [Fact]
    public void ExecuteQaBuildingBurnoutStimulusQueuesBoundStimulusAndReportsTargetFields()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 8,
            Height: 6,
            Depth: 4,
            TickCount: 12,
            QueuedChangeCount: 2,
            LastDeltaCount: 0);
        RecordingStateProvider stateProvider = new(state);
        RecordingBuildingBurnoutStimulus buildingBurnoutStimulus = new(
            new TimberbornQaBuildingBurnoutStimulusResult(91, 3, 4, 2, 57, 15, 0, 2));
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            buildingBurnoutStimulus,
            logSink,
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-building-burnout-stimulus");

        Assert.True(result.Success);
        Assert.Equal("qa-building-burnout-stimulus", result.Command);
        Assert.Equal(["help", "qa-building-burnout-stimulus", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal(1, buildingBurnoutStimulus.CallCount);
        Assert.Equal(2, stateProvider.CallCount);
        Assert.Contains("target_index=91", result.Message);
        Assert.Contains("target_x=3", result.Message);
        Assert.Contains("target_y=4", result.Message);
        Assert.Contains("target_z=2", result.Message);
        Assert.Contains("scanned_cells=57", result.Message);
        Assert.Contains("set_heat=15", result.Message);
        Assert.Contains("set_fuel=0", result.Message);
        Assert.Contains("queued_field_changes=2", result.Message);
        Assert.Contains("queued_changes=2", result.ResultToken);
        Assert.Contains("tick_count=12", result.ResultToken);
        Assert.Contains("wildfire_command_request command=qa-building-burnout-stimulus", logSink.InfoMessages);
        Assert.Contains(result.ResultToken, logSink.InfoMessages);
    }

    [Fact]
    public void ExecuteQaWaterSuppressionStimulusQueuesBoundStimulusAndReportsTargetFields()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 8,
            Height: 6,
            Depth: 4,
            TickCount: 12,
            QueuedChangeCount: 1,
            LastDeltaCount: 0);
        RecordingStateProvider stateProvider = new(state);
        RecordingWaterSuppressionStimulus waterSuppressionStimulus = new(
            new TimberbornQaWaterSuppressionStimulusResult(
                TimberbornQaFieldTargetSelectors.Default,
                91,
                3,
                4,
                2,
                WildfireMaterialClass.Tree,
                77u,
                498,
                3,
                1,
                TargetSoilContamination: 6,
                IsAffectedCellContaminated: true,
                IsContaminatedSuppressionInput: false,
                IsBadwaterSuppressionInput: false));
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            waterSuppressionStimulus,
            logSink,
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-water-suppression-stimulus");

        Assert.True(result.Success);
        Assert.Equal("qa-water-suppression-stimulus", result.Command);
        Assert.Equal(["help", "qa-readiness", "qa-water-suppression-stimulus", "status"], result.KnownCommands);
        Assert.Equal(1, waterSuppressionStimulus.CallCount);
        Assert.Equal([TimberbornQaFieldTargetSelectors.Default], waterSuppressionStimulus.TargetSelectors);
        Assert.Equal(2, stateProvider.CallCount);
        Assert.Contains("target_selector=burnable", result.Message);
        Assert.Contains("target_index=91", result.Message);
        Assert.Contains("target_x=3", result.Message);
        Assert.Contains("target_y=4", result.Message);
        Assert.Contains("target_z=2", result.Message);
        Assert.Contains("target_material=Tree", result.Message);
        Assert.Contains("companion_target_id=77", result.Message);
        Assert.Contains("target_soil_contamination=6", result.Message);
        Assert.Contains("affected_cell_contaminated=true", result.Message);
        Assert.Contains("contaminated_suppression_input=false", result.Message);
        Assert.Contains("badwater_suppression_input=false", result.Message);
        Assert.Contains("initial_cell=498", result.Message);
        Assert.Contains("set_water=3", result.Message);
        Assert.Contains("queued_water_changes=1", result.Message);
        Assert.Contains("queued_changes=1", result.ResultToken);
        Assert.Contains("tick_count=12", result.ResultToken);
        Assert.Contains("wildfire_command_request command=qa-water-suppression-stimulus", logSink.InfoMessages);
        Assert.Contains(result.ResultToken, logSink.InfoMessages);
    }

    [Theory]
    [InlineData("clean", 0, 0, false)]
    [InlineData("tainted", 7, 1, true)]
    public void ExecuteQaAshWaterStimulusQueuesBoundAshAndWaterOnSameTarget(
        string target,
        byte ashContamination,
        int expectedWaterTaintAttempts,
        bool expectedWaterTaint)
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 8,
            Height: 6,
            Depth: 4,
            TickCount: 12,
            QueuedChangeCount: 1,
            LastDeltaCount: 0,
            AshWaterWashoutCandidateAshCells: 1,
            AshWaterWashoutCleanAshWashed: target == "clean" ? 1 : 0,
            AshWaterWashoutTaintedAshWashed: target == "tainted" ? 1 : 0,
            AshWaterWashoutWaterTaintAttempts: expectedWaterTaintAttempts,
            AshWaterWashoutWaterTaintSuccesses: 0,
            AshWaterWashoutNoOpCells: 0);
        RecordingStateProvider stateProvider = new(state);
        RecordingAshWaterStimulus ashWaterStimulus = new(
            new TimberbornQaAshWaterStimulusResult(
                target,
                target,
                91,
                3,
                4,
                2,
                WildfireMaterialClass.Tree,
                77u,
                498,
                3,
                ashContamination,
                3,
                QueuedAshChangeCount: 1,
                QueuedWaterChangeCount: 1,
                ExpectedWaterTaintAttemptCount: expectedWaterTaintAttempts,
                ExpectedWaterTaint: expectedWaterTaint));
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            logSink,
            ashWaterStimulus: ashWaterStimulus,
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute($"qa-ash-water-stimulus {target}");

        Assert.True(result.Success);
        Assert.Equal("qa-ash-water-stimulus", result.Command);
        Assert.Equal(["help", "qa-ash-water-stimulus", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal([target], ashWaterStimulus.Targets);
        Assert.Equal(2, stateProvider.CallCount);
        Assert.Contains($"target={target}", result.Message);
        Assert.Contains($"ash_quality={target}", result.Message);
        Assert.Contains("target_index=91", result.Message);
        Assert.Contains("target_x=3", result.Message);
        Assert.Contains("target_y=4", result.Message);
        Assert.Contains("target_z=2", result.Message);
        Assert.Contains("target_material=Tree", result.Message);
        Assert.Contains("companion_target_id=77", result.Message);
        Assert.Contains("initial_cell=498", result.Message);
        Assert.Contains("set_ash=3", result.Message);
        Assert.Contains($"set_ash_contamination={ashContamination}", result.Message);
        Assert.Contains("set_water=3", result.Message);
        Assert.Contains("queued_ash_changes=1", result.Message);
        Assert.Contains("queued_water_changes=1", result.Message);
        Assert.Contains($"expected_water_taint_attempts={expectedWaterTaintAttempts}", result.Message);
        Assert.Contains(
            $"expected_water_taint={expectedWaterTaint.ToString().ToLowerInvariant()}",
            result.Message);
        Assert.Contains($"ash_water_washout_water_taint_attempts={expectedWaterTaintAttempts}", result.ResultToken);
        Assert.Contains("wildfire_command_request command=qa-ash-water-stimulus", logSink.InfoMessages);
        Assert.Contains(result.ResultToken, logSink.InfoMessages);
    }

    [Theory]
    [InlineData("qa-delta-stimulus tree", "tree")]
    [InlineData("qa-delta-stimulus contaminated-tree", "contaminated-tree")]
    [InlineData("qa-delta-stimulus tainted-ash", "tainted-ash")]
    [InlineData("qa-delta-stimulus selected-tree", "selected-tree")]
    [InlineData("qa-delta-stimulus beaver-exposure", "beaver-exposure")]
    [InlineData("qa-delta-stimulus toxic-beaver-exposure", "toxic-beaver-exposure")]
    [InlineData("qa-delta-stimulus infrastructure", "infrastructure")]
    [InlineData("qa-delta-stimulus dynamite", "dynamite")]
    [InlineData("qa-delta-stimulus detonator", "detonator")]
    [InlineData("qa-delta-stimulus tunnel", "tunnel")]
    [InlineData("qa-delta-stimulus path-infrastructure", "path-infrastructure")]
    [InlineData("qa-delta-stimulus power-infrastructure", "power-infrastructure")]
    [InlineData("qa-delta-stimulus water-infrastructure", "water-infrastructure")]
    [InlineData("qa-delta-stimulus district-center", "district-center")]
    [InlineData("qa-delta-stimulus lodge", "lodge")]
    [InlineData("qa-water-suppression-stimulus storage", "storage")]
    [InlineData("qa-water-suppression-stimulus contaminated-tree", "contaminated-tree")]
    public void ImportedFieldStimulusCommandsAcceptAllowlistedTargetSelectors(string command, string selector)
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 8,
            Height: 6,
            Depth: 4,
            TickCount: 12,
            QueuedChangeCount: 1,
            LastDeltaCount: 0);
        RecordingStateProvider stateProvider = new(state);
        RecordingDeltaStimulus deltaStimulus = new(
            new TimberbornQaDeltaStimulusResult(selector, 91, 3, 4, 2, WildfireMaterialClass.Tree, 77u, 498, 15, 1));
        RecordingWaterSuppressionStimulus waterSuppressionStimulus = new(
            new TimberbornQaWaterSuppressionStimulusResult(selector, 91, 3, 4, 2, WildfireMaterialClass.Storage, 77u, 498, 3, 1));
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            deltaStimulus,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            waterSuppressionStimulus,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute(command);

        Assert.True(result.Success);
        Assert.Contains($"target_selector={selector}", result.Message);
        Assert.Equal(
            StringComparer.OrdinalIgnoreCase.Equals(result.Command, "qa-delta-stimulus") ? [selector] : [],
            deltaStimulus.TargetSelectors);
        Assert.Equal(
            StringComparer.OrdinalIgnoreCase.Equals(result.Command, "qa-water-suppression-stimulus") ? [selector] : [],
            waterSuppressionStimulus.TargetSelectors);
    }

    [Fact]
    public void WaterSuppressionStimulusRejectsDirectConsequenceTargetSelectors()
    {
        RecordingWaterSuppressionStimulus waterSuppressionStimulus = new(
            new TimberbornQaWaterSuppressionStimulusResult(
                TimberbornQaFieldTargetSelectors.Dynamite,
                91,
                3,
                4,
                2,
                WildfireMaterialClass.Infrastructure,
                77u,
                498,
                3,
                1));
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(new TimberbornQaCommandState(IsSimulatorIntegrated: true, WildfireEnabled: true)),
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            waterSuppressionStimulus,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-water-suppression-stimulus dynamite");

        Assert.False(result.Success);
        Assert.Contains("does not accept arguments", result.Message);
        Assert.Equal(0, waterSuppressionStimulus.CallCount);
    }

    [Fact]
    public void ExecuteQaBurnDurationStimulusQueuesNamedTargetAndReportsProofFields()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 8,
            Height: 6,
            Depth: 4,
            TickCount: 12,
            QueuedChangeCount: 1,
            LastDeltaCount: 0,
            BurnDurationProofTarget: "high",
            BurnDurationProofTargetIndex: 91,
            BurnDurationProofTargetX: 3,
            BurnDurationProofTargetY: 4,
            BurnDurationProofTargetZ: 2,
            BurnDurationProofInitialFuel: 15,
            BurnDurationProofQueuedTick: 11,
            BurnDurationProofTimeoutTicks: 64,
            BurnDurationProofSustainedHeatTicks: 12,
            BurnDurationProofSustainedHeatAppliedTicks: 0,
            BurnDurationProofSustainedHeatComplete: false,
            BurnDurationProofStatus: "queued");
        RecordingStateProvider stateProvider = new(state);
        RecordingBurnDurationStimulus burnDurationStimulus = new(
            new TimberbornQaBurnDurationStimulusResult(
                "high",
                91,
                3,
                4,
                2,
                WildfireMaterialClass.Tree,
                77u,
                13311,
                15,
                15,
                64,
                12,
                12));
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            burnDurationStimulus,
            logSink,
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-burn-duration-stimulus high");

        Assert.True(result.Success);
        Assert.Equal("qa-burn-duration-stimulus", result.Command);
        Assert.Equal(["help", "qa-burn-duration-stimulus", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal(["high"], burnDurationStimulus.Targets);
        Assert.Equal(2, stateProvider.CallCount);
        Assert.Contains("target=high", result.Message);
        Assert.Contains("target_index=91", result.Message);
        Assert.Contains("target_x=3", result.Message);
        Assert.Contains("target_y=4", result.Message);
        Assert.Contains("target_z=2", result.Message);
        Assert.Contains("target_material=Tree", result.Message);
        Assert.Contains("companion_target_id=77", result.Message);
        Assert.Contains("initial_cell=13311", result.Message);
        Assert.Contains("initial_fuel=15", result.Message);
        Assert.Contains("set_heat=15", result.Message);
        Assert.Contains("timeout_ticks=64", result.Message);
        Assert.Contains("sustained_heat_ticks=12", result.Message);
        Assert.Contains("queued_heat_changes=12", result.Message);
        Assert.Contains("burn_duration_proof_target=high", result.ResultToken);
        Assert.Contains("burn_duration_proof_initial_fuel=15", result.ResultToken);
        Assert.Contains("burn_duration_proof_sustained_heat_ticks=12", result.ResultToken);
        Assert.Contains("burn_duration_proof_sustained_heat_applied_ticks=0", result.ResultToken);
        Assert.Contains("burn_duration_proof_sustained_heat_complete=false", result.ResultToken);
        Assert.Contains("burn_duration_proof_status=queued", result.ResultToken);
        Assert.Contains("wildfire_command_request command=qa-burn-duration-stimulus", logSink.InfoMessages);
        Assert.Contains(result.ResultToken, logSink.InfoMessages);
    }

    [Fact]
    public void QueueQaDeltaStimulusRegistersExactlyOneImportedTargetIgnitionChange()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus();

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal((byte)15, result.SetHeat);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Null(change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaDeltaStimulusTaintedAshQueuesSimulatorAshContaminationOnly()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaDeltaStimulusResult result =
            fireSystem.Qa.QueueQaDeltaStimulus(TimberbornQaFieldTargetSelectors.TaintedAsh);

        Assert.Equal(TimberbornQaFieldTargetSelectors.TaintedAsh, result.TargetSelector);
        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal("qa_tainted_ash_field", result.TargetSource);
        Assert.Equal(0, result.SetHeat);
        Assert.Equal(0, result.QueuedHeatChangeCount);
        Assert.Equal((byte)3, result.SetAsh);
        Assert.Equal((byte)7, result.SetAshContamination);
        Assert.Equal(1, result.QueuedAshChangeCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Null(change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Null(change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal((byte)3, change.SetAsh);
        Assert.Equal((byte)7, change.SetAshContamination);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaDeltaStimulusBeaverExposureQueuesFullFieldStateAtSampledCandidateCells()
    {
        RecordingFireSimulator simulator = new(width: 5, height: 5, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        FireGrid grid = new(simulator.Width, simulator.Height, simulator.Depth);
        int beaverCellIndex = grid.ToIndex(2, 3, 1);
        int[] candidateCellIndices =
        [
            grid.ToIndex(1, 2, 1),
            beaverCellIndex,
            grid.ToIndex(3, 4, 1),
        ];

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.BeaverExposure,
            beaverExposureTarget: TimberbornBeaverFieldExposureQaTarget.Available(
                "beaver-1",
                beaverX: 2,
                beaverY: 3,
                beaverZ: 1,
                cellIndex: beaverCellIndex,
                x: 2,
                y: 3,
                z: 1,
                candidateCellCount: candidateCellIndices.Length,
                sampledBeaverCount: 1,
                skippedBoundedSamplingCount: 0,
                cellIndices: candidateCellIndices));

        Assert.Equal(TimberbornQaFieldTargetSelectors.BeaverExposure, result.TargetSelector);
        Assert.Equal(beaverCellIndex, result.CellIndex);
        Assert.Equal(2, result.X);
        Assert.Equal(3, result.Y);
        Assert.Equal(1, result.Z);
        Assert.Equal("beaver_candidate_cell", result.TargetSource);
        Assert.Equal("beaver-1", result.BeaverExposureTargetBeaverId);
        Assert.Equal(candidateCellIndices.Length, result.BeaverExposureTargetCandidateCells);
        Assert.Equal(1, result.BeaverExposureTargetSampledBeavers);
        Assert.Equal(PackedCell.Heat((ushort)result.SustainedHeatSetCell!.Value), result.SetHeat);
        Assert.Equal(12, result.SustainedHeatRequestedCycleCount);
        Assert.Equal(12, result.SustainedHeatRemainingCycleCount);
        Assert.Equal(candidateCellIndices.Length, simulator.RegisteredChanges.Count);
        Assert.Equal(candidateCellIndices, simulator.RegisteredChanges.Select(static change => change.CellIndex).ToArray());
        FireSimChange change = simulator.RegisteredChanges[1];
        ushort queuedCell = change.SetCell ?? throw new InvalidOperationException("Expected a queued full field state.");
        Assert.Equal((ushort)result.SustainedHeatSetCell.Value, queuedCell);
        Assert.All(simulator.RegisteredChanges, registeredChange => Assert.Null(registeredChange.SetHeat));
        FireVisualSample visualSample = FireVisualField.FromPackedCell(queuedCell);
        Assert.True(visualSample.Smoke >= TimberbornBeaverFieldExposureTelemetry.RespiratorySmokeThreshold);
        Assert.True(visualSample.Smoke < TimberbornBeaverFieldExposureTelemetry.ToxicSmokeThreshold);
        Assert.True(visualSample.Fire < TimberbornBeaverFieldExposureTelemetry.BurnFireThreshold);
    }

    [Fact]
    public void QueueQaDeltaStimulusToxicBeaverExposureQueuesContaminatedSmokeAtSampledCandidateCells()
    {
        RecordingFireSimulator simulator = new(width: 5, height: 5, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        FireGrid grid = new(simulator.Width, simulator.Height, simulator.Depth);
        int beaverCellIndex = grid.ToIndex(2, 3, 1);
        int[] candidateCellIndices =
        [
            grid.ToIndex(1, 2, 1),
            beaverCellIndex,
            grid.ToIndex(3, 4, 1),
        ];

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            "toxic-beaver-exposure",
            beaverExposureTarget: TimberbornBeaverFieldExposureQaTarget.Available(
                "beaver-1",
                beaverX: 2,
                beaverY: 3,
                beaverZ: 1,
                cellIndex: beaverCellIndex,
                x: 2,
                y: 3,
                z: 1,
                candidateCellCount: candidateCellIndices.Length,
                sampledBeaverCount: 1,
                skippedBoundedSamplingCount: 0,
                cellIndices: candidateCellIndices));

        Assert.Equal("toxic-beaver-exposure", result.TargetSelector);
        Assert.Equal(beaverCellIndex, result.CellIndex);
        Assert.Equal(2, result.X);
        Assert.Equal(3, result.Y);
        Assert.Equal(1, result.Z);
        Assert.Equal("beaver_candidate_toxic_smoke_cell", result.TargetSource);
        Assert.Equal("beaver-1", result.BeaverExposureTargetBeaverId);
        Assert.Equal(candidateCellIndices.Length, result.BeaverExposureTargetCandidateCells);
        Assert.Equal(1, result.BeaverExposureTargetSampledBeavers);
        Assert.Equal((byte)5, result.SetSmoke);
        Assert.Equal((byte)7, result.SetSmokeContamination);
        Assert.Equal(candidateCellIndices.Length, result.QueuedSmokeChangeCount);
        Assert.Equal(candidateCellIndices.Length, simulator.RegisteredChanges.Count);
        Assert.Equal(candidateCellIndices, simulator.RegisteredChanges.Select(static change => change.CellIndex).ToArray());
        Assert.All(simulator.RegisteredChanges, registeredChange =>
        {
            Assert.Equal((byte)5, registeredChange.SetSmoke);
            Assert.Equal((byte)7, registeredChange.SetSmokeContamination);
        });
    }

    [Fact]
    public void QueueQaDeltaStimulusBeaverExposureDoesNotQueueWhenPositionSamplingIsUnavailable()
    {
        RecordingFireSimulator simulator = new(width: 5, height: 5, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => fireSystem.Qa.QueueQaDeltaStimulus(
                TimberbornQaFieldTargetSelectors.BeaverExposure,
                beaverExposureTarget: TimberbornBeaverFieldExposureQaTarget.Unavailable(
                    "position_missing",
                    skippedNoPositionApiCount: 1)));

        Assert.Contains("position_missing", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
    }

    [Fact]
    public void QueueQaDeltaStimulusTargetsRegisteredCropDepthBeforeCenterFallback()
    {
        RecordingFireSimulator simulator = new(width: 50, height: 50, depth: 23);
        TimberbornFireSystem fireSystem = new(simulator);
        FireGrid grid = new(50, 50, 23);
        int cropCellIndex = grid.ToIndex(25, 25, 3);
        TimberbornBurnDamageTargetState cropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi-25-25-3",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [cropCellIndex, grid.ToIndex(25, 26, 3)],
            ["Kohlrabi"]);
        TimberbornBurnDamageTargetState treeTarget = CreateOrganicBurnDamageState(
            "tree-center",
            "Tree.Pine",
            TimberbornBurnDamageTargetKind.Tree,
            [grid.ToIndex(25, 25, 4)],
            ["Log"]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            targetSelector: TimberbornQaFieldTargetSelectors.Crop,
            burnDamageTargets: new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [treeTarget.TargetKey] = treeTarget,
                [cropTarget.TargetKey] = cropTarget,
            });

        Assert.Equal(cropCellIndex, result.CellIndex);
        Assert.Equal(25, result.X);
        Assert.Equal(25, result.Y);
        Assert.Equal(3, result.Z);
        Assert.Equal("registered_crop_target", result.TargetSource);
        Assert.Equal(2, result.RegisteredBurnDamageTargetCount);
        Assert.Equal(1, result.RegisteredCropBurnTargetCount);
        Assert.Equal(2, result.RegisteredCropBurnOwnedCellCount);
        Assert.Equal("crop-kohlrabi-25-25-3", result.BurnDamageTargetKey);
        Assert.Equal("Crop.Kohlrabi", result.BurnDamageSpecId);
        Assert.Equal(TimberbornBurnDamageTargetKind.Crop, result.BurnDamageTargetKind);
        Assert.Equal(2, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte?)1, result.BurnDamageProbeFuel);
        Assert.Equal((byte?)0, result.BurnDamageSpendFuel);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        Assert.Null(result.SustainedHeatRequestedCycleCount);
        Assert.Null(result.SustainedHeatRemainingCycleCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(cropCellIndex, change.CellIndex);
        Assert.Null(change.SetWater);
        Assert.Equal((byte)1, change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
        Assert.Equal((byte)3, change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
    }

    [Fact]
    public void QueueQaDeltaStimulusTargetsSelectedCropBeforeAutomaticRegisteredCrop()
    {
        RecordingFireSimulator simulator = new(width: 50, height: 50, depth: 23);
        TimberbornFireSystem fireSystem = new(simulator);
        FireGrid grid = new(50, 50, 23);
        int automaticCropCellIndex = grid.ToIndex(25, 25, 3);
        int selectedCropCellIndex = grid.ToIndex(7, 8, 2);
        TimberbornBurnDamageTargetState automaticCropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi-auto",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [automaticCropCellIndex],
            ["Kohlrabi"]);
        TimberbornBurnDamageTargetState selectedCropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi-selected",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [selectedCropCellIndex],
            ["Kohlrabi"]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            targetSelector: TimberbornQaFieldTargetSelectors.Crop,
            burnDamageTargets: new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [automaticCropTarget.TargetKey] = automaticCropTarget,
                [selectedCropTarget.TargetKey] = selectedCropTarget,
            },
            selectedCropTarget: new TimberbornQaSelectedCropTarget(
                selectedCropCellIndex,
                7,
                8,
                2,
                "selected_crop_target"));

        Assert.Equal(selectedCropCellIndex, result.CellIndex);
        Assert.Equal("selected_crop_target", result.TargetSource);
        Assert.Equal("crop-kohlrabi-selected", result.BurnDamageTargetKey);
        Assert.Equal(TimberbornBurnDamageTargetKind.Crop, result.BurnDamageTargetKind);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        Assert.Equal(2, result.RegisteredCropBurnTargetCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(selectedCropCellIndex, change.CellIndex);
        Assert.Null(change.SetWater);
        Assert.Equal((byte)1, change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
        Assert.Equal((byte)3, change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
    }

    [Fact]
    public void QueueQaDeltaStimulusBushTargetsRegisteredHarvestableResource()
    {
        RecordingFireSimulator simulator = new(width: 50, height: 50, depth: 23);
        TimberbornFireSystem fireSystem = new(simulator);
        FireGrid grid = new(50, 50, 23);
        int cropCellIndex = grid.ToIndex(25, 25, 3);
        int bushCellIndex = grid.ToIndex(8, 9, 2);
        TimberbornBurnDamageTargetState cropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [cropCellIndex],
            ["Kohlrabi"]);
        TimberbornBurnDamageTargetState bushTarget = CreateOrganicBurnDamageState(
            "resource-blueberry-bush",
            "BlueberryBush",
            TimberbornBurnDamageTargetKind.Resource,
            [bushCellIndex],
            ["Blueberry"]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            targetSelector: TimberbornQaFieldTargetSelectors.Bush,
            burnDamageTargets: new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [cropTarget.TargetKey] = cropTarget,
                [bushTarget.TargetKey] = bushTarget,
            });

        Assert.Equal(TimberbornQaFieldTargetSelectors.Bush, result.TargetSelector);
        Assert.Equal(bushCellIndex, result.CellIndex);
        Assert.Equal("resource-blueberry-bush", result.BurnDamageTargetKey);
        Assert.Equal("BlueberryBush", result.BurnDamageSpecId);
        Assert.Equal(TimberbornBurnDamageTargetKind.Resource, result.BurnDamageTargetKind);
        Assert.Equal(2, result.RegisteredCropBurnTargetCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(bushCellIndex, change.CellIndex);
        Assert.Equal((byte)1, change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
    }

    [Fact]
    public void QaDeltaStimulusSustainsMaxHeatSetCellAcrossTwelveSuccessfulDispatches()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = new(simulator);
        FireGrid grid = new(4, 6, 2);
        int selectedCropCellIndex = grid.ToIndex(1, 3, 1);
        TimberbornBurnDamageTargetState selectedCropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi-selected",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [selectedCropCellIndex],
            ["Kohlrabi"]);
        TimberbornQaDeltaStimulusResult queued = fireSystem.Qa.QueueQaDeltaStimulus(
            burnDamageTargets: new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [selectedCropTarget.TargetKey] = selectedCropTarget,
            });

        Enumerable.Range(0, 12)
            .ToList()
            .ForEach(_ => fireSystem.Tick());

        TimberbornQaDeltaStimulusSustainedHeatState state =
            Assert.IsType<TimberbornQaDeltaStimulusSustainedHeatState>(
                fireSystem.Qa.QaDeltaStimulusSustainedHeatState);
        Assert.Equal(12, simulator.TickCallCount);
        Assert.Equal(12, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, change =>
        {
            Assert.Equal(queued.CellIndex, change.CellIndex);
            Assert.Null(change.SetCell);
            Assert.Equal((byte)15, change.SetHeat);
        });
        Assert.Equal(12, state.RequestedCycleCount);
        Assert.Equal(12, state.CompletedCycleCount);
        Assert.Equal(0, state.RemainingCycleCount);
        Assert.Null(state.QueuedCycleNumber);
        Assert.Equal(12u, state.LastCompletedTick);
        Assert.False(state.IsActive);
    }

    [Fact]
    public void SelectedBlueberryHarvestableResolvesToRegisteredOrganicResourceTarget()
    {
        FireGrid grid = new(50, 50, 23);
        int selectedBlueberryCellIndex = grid.ToIndex(11, 12, 2);
        TimberbornBurnDamageTargetState blueberryTarget = CreateOrganicBurnDamageState(
            "harvestable-blueberry-selected",
            "BlueberryBush",
            TimberbornBurnDamageTargetKind.Resource,
            [selectedBlueberryCellIndex],
            ["Berries"]);

        TimberbornQaSelectedCropTarget target = TimberbornSelectedCropTargetProvider.ResolveSelectedTarget(
            grid,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [blueberryTarget.TargetKey] = blueberryTarget,
            },
            [selectedBlueberryCellIndex]);

        Assert.Equal(new TimberbornQaSelectedCropTarget(
            selectedBlueberryCellIndex,
            11,
            12,
            2,
            "selected_crop_target"), target);
    }

    [Fact]
    public void SelectedCuttableLogResourceDoesNotResolveAsCropTarget()
    {
        FireGrid grid = new(50, 50, 23);
        int selectedLogCellIndex = grid.ToIndex(11, 12, 2);
        TimberbornBurnDamageTargetState logTarget = CreateOrganicBurnDamageState(
            "cuttable-oak-log-selected",
            "Tree.Oak",
            TimberbornBurnDamageTargetKind.Resource,
            [selectedLogCellIndex],
            ["Log"]);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            TimberbornSelectedCropTargetProvider.ResolveSelectedTarget(
                grid,
                new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
                {
                    [logTarget.TargetKey] = logTarget,
                },
                [selectedLogCellIndex]));

        Assert.Equal(
            "Selected Timberborn object did not resolve to a registered crop or harvestable burn-damage target.",
            exception.Message);
    }

    [Fact]
    public void QueueQaDeltaStimulusInfrastructureProbeRequiresTwf075OwnedTarget()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            });

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => fireSystem.Qa.QueueQaDeltaStimulus(TimberbornQaFieldTargetSelectors.Infrastructure));

        Assert.Contains("requires registered TWF-075 burn-damage targets", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaDeltaStimulusBuildingProbeSpendsEnoughFuelForConstructionRollback()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        TimberbornBurnDamageTargetState state = CreateBurnDamageState(
            "structure:owned",
            "GathererFlag.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 12,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 0,
            ownedCellIndices: [38]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Building,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [state.TargetKey] = state,
            });

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Building, result.MaterialClass);
        Assert.Equal("structure:owned", result.BurnDamageTargetKey);
        Assert.Equal("GathererFlag.Folktails(Clone)", result.BurnDamageSpecId);
        Assert.Equal(30, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)12, result.BurnDamageProbeFuel);
        Assert.Equal((byte)9, result.BurnDamageSpendFuel);
        Assert.Equal(3, result.BurnDamageProbeFuel - result.BurnDamageSpendFuel);
        Assert.Equal(2, result.QueuedHeatChangeCount);

        fireSystem.Tick();
        fireSystem.Tick();

        FireSimChange spendChange = Assert.Single(simulator.RegisteredChanges.Skip(1));
        Assert.Equal(38, spendChange.CellIndex);
        Assert.Equal((byte)9, spendChange.SetFuel);
        Assert.Equal((byte)15, spendChange.SetHeat);
        Assert.Equal((byte)2, spendChange.SetFlammability);
    }

    [Fact]
    public void QueueQaDeltaStimulusBuildingProbeSelectsStructureWithAcceptanceCapacity()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        TimberbornBurnDamageTargetState almostSpentState = CreateBurnDamageState(
            "structure:aaa-almost-spent",
            "WindTurbine.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 5,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 28,
            ownedCellIndices: [38]);
        TimberbornBurnDamageTargetState lowCapacityState = CreateBurnDamageState(
            "structure:bbb-low-capacity",
            "GathererFlag.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 6,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 27,
            ownedCellIndices: [39]);
        TimberbornBurnDamageTargetState highCapacityState = CreateBurnDamageState(
            "structure:zzz-high-capacity",
            "LumberMill.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 8,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 22,
            ownedCellIndices: [40]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Building,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [almostSpentState.TargetKey] = almostSpentState,
                [lowCapacityState.TargetKey] = lowCapacityState,
                [highCapacityState.TargetKey] = highCapacityState,
            });

        Assert.Equal(40, result.CellIndex);
        Assert.Equal("structure:zzz-high-capacity", result.BurnDamageTargetKey);
        Assert.Equal("LumberMill.Folktails(Clone)", result.BurnDamageSpecId);
        Assert.Equal(8, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)8, result.BurnDamageProbeFuel);
        Assert.Equal((byte)5, result.BurnDamageSpendFuel);
        Assert.Equal(3, result.BurnDamageProbeFuel - result.BurnDamageSpendFuel);

        fireSystem.Tick();
        fireSystem.Tick();

        FireSimChange spendChange = Assert.Single(simulator.RegisteredChanges.Skip(1));
        Assert.Equal(40, spendChange.CellIndex);
        Assert.Equal((byte)5, spendChange.SetFuel);
    }

    [Fact]
    public void QueueQaDeltaStimulusLodgeProbeSelectsImportedLodgeOnly()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateBuildingSource(2, 3, 1, "Lodge.Folktails(Clone)", 77u),
            new TimberbornBuildingAdapter().CreateBuildingSource(3, 3, 1, "LumberMill.Folktails(Clone)", 88u));
        TimberbornBurnDamageTargetState lodgeState = CreateBurnDamageState(
            "structure:lodge-folktails",
            "Lodge.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 8,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 22,
            ownedCellIndices: [38]);
        TimberbornBurnDamageTargetState lumberMillState = CreateBurnDamageState(
            "structure:lumber-mill",
            "LumberMill.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 12,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 0,
            ownedCellIndices: [39]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Lodge,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [lodgeState.TargetKey] = lodgeState,
                [lumberMillState.TargetKey] = lumberMillState,
            });

        Assert.Equal(TimberbornQaFieldTargetSelectors.Lodge, result.TargetSelector);
        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Building, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal("structure:lodge-folktails", result.BurnDamageTargetKey);
        Assert.Equal("Lodge.Folktails(Clone)", result.BurnDamageSpecId);
        Assert.Equal(TimberbornBurnDamageTargetKind.Structure, result.BurnDamageTargetKind);
        Assert.Equal(8, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)8, result.BurnDamageProbeFuel);
        Assert.Equal((byte)5, result.BurnDamageSpendFuel);
        Assert.Equal(2, result.QueuedHeatChangeCount);

        FireSimChange primeChange = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, primeChange.CellIndex);
        Assert.Equal((byte)8, primeChange.SetFuel);
        Assert.Equal((byte)15, primeChange.SetHeat);
        Assert.Equal((byte)2, primeChange.SetFlammability);
    }

    [Fact]
    public void QueueQaDeltaStimulusLodgeProbeRequiresImportedLodgeTarget()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateBuildingSource(3, 3, 1, "LumberMill.Folktails(Clone)", 88u));
        TimberbornBurnDamageTargetState lodgeState = CreateBurnDamageState(
            "structure:lodge-folktails",
            "Lodge.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 8,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 22,
            ownedCellIndices: [38]);
        TimberbornBurnDamageTargetState nonLodgeState = CreateBurnDamageState(
            "structure:lumber-mill",
            "LumberMill.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 12,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 0,
            ownedCellIndices: [39]);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            fireSystem.Qa.QueueQaDeltaStimulus(
                TimberbornQaFieldTargetSelectors.Lodge,
                new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
                {
                    [lodgeState.TargetKey] = lodgeState,
                    [nonLodgeState.TargetKey] = nonLodgeState,
                }));

        Assert.Contains("No TWF-075 burn-damage owned target was found for QA selector 'lodge'", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaDeltaStimulusInfrastructureStagesBurnDamageFuelSpendOnTwf075OwnedCell()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            });
        TimberbornBurnDamageTargetState state = CreateBurnDamageState(
            "infrastructure-target",
            "PowerWheel",
            TimberbornBurnDamageTargetKind.Infrastructure,
            fuelValue: 6,
            flammability: 2,
            damageCapacity: 10,
            damageTaken: 3,
            ownedCellIndices: [38]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Infrastructure,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [state.TargetKey] = state,
            });

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Infrastructure, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal("infrastructure-target", result.BurnDamageTargetKey);
        Assert.Equal("PowerWheel", result.BurnDamageSpecId);
        Assert.Equal(TimberbornBurnDamageTargetKind.Infrastructure, result.BurnDamageTargetKind);
        Assert.Equal(7, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)6, result.BurnDamageProbeFuel);
        Assert.Equal((byte)5, result.BurnDamageSpendFuel);
        Assert.Equal((byte)15, result.SetHeat);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        FireSimChange primeChange = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, primeChange.CellIndex);
        Assert.Null(primeChange.SetWater);
        Assert.Equal((byte)6, primeChange.SetFuel);
        Assert.Equal((byte)15, primeChange.SetHeat);
        Assert.Equal((byte)2, primeChange.SetFlammability);
        Assert.Null(primeChange.SetBurningLevel);
        Assert.Null(primeChange.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);

        fireSystem.Tick();

        Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);

        fireSystem.Tick();

        Assert.Equal(2, simulator.RegisteredChanges.Count);
        FireSimChange spendChange = simulator.RegisteredChanges[1];
        Assert.Equal(38, spendChange.CellIndex);
        Assert.Null(spendChange.SetWater);
        Assert.Equal((byte)5, spendChange.SetFuel);
        Assert.Equal((byte)15, spendChange.SetHeat);
        Assert.Equal((byte)2, spendChange.SetFlammability);
        Assert.Null(spendChange.SetBurningLevel);
        Assert.Null(spendChange.SetTerrain);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Theory]
    [InlineData(TimberbornQaFieldTargetSelectors.PowerInfrastructure, "power_infrastructure:owned", "PowerWheel")]
    [InlineData(TimberbornQaFieldTargetSelectors.WaterInfrastructure, "water_infrastructure:owned", "WaterPump")]
    public void QueueQaDeltaStimulusInfrastructureSelectorsRequireMatchingOwnedPrefix(
        string selector,
        string expectedTargetKey,
        string expectedSpecId)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            },
            new TimberbornBuildingAdapter().CreateNonBurnableSource(3, 3, 1) with
            {
                CompanionTargetId = 88u,
            });
        TimberbornBurnDamageTargetState powerState = CreateBurnDamageState(
            "power_infrastructure:owned",
            "PowerWheel",
            TimberbornBurnDamageTargetKind.Infrastructure,
            fuelValue: 6,
            flammability: 2,
            damageCapacity: 10,
            damageTaken: 3,
            ownedCellIndices: [38]);
        TimberbornBurnDamageTargetState waterState = CreateBurnDamageState(
            "water_infrastructure:owned",
            "WaterPump",
            TimberbornBurnDamageTargetKind.Infrastructure,
            fuelValue: 5,
            flammability: 1,
            damageCapacity: 9,
            damageTaken: 2,
            ownedCellIndices: [39]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            selector,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [powerState.TargetKey] = powerState,
                [waterState.TargetKey] = waterState,
            });

        Assert.Equal(expectedTargetKey, result.BurnDamageTargetKey);
        Assert.Equal(expectedSpecId, result.BurnDamageSpecId);
    }

    [Fact]
    public void QueueQaDeltaStimulusPathInfrastructureAllowsZeroCapacityValidNoOpProbe()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            });
        TimberbornBurnDamageTargetState state = CreateBurnDamageState(
            "path_infrastructure:zero",
            "Path.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Infrastructure,
            fuelValue: 0,
            flammability: 0,
            damageCapacity: 0,
            damageTaken: 0,
            ownedCellIndices: [38]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.PathInfrastructure,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [state.TargetKey] = state,
            });

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Infrastructure, result.MaterialClass);
        Assert.Equal("path_infrastructure:zero", result.BurnDamageTargetKey);
        Assert.Equal(0, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)1, result.BurnDamageProbeFuel);
        Assert.Equal((byte)0, result.BurnDamageSpendFuel);
        Assert.Equal(2, result.QueuedHeatChangeCount);
    }

    [Theory]
    [InlineData(TimberbornQaFieldTargetSelectors.Dynamite, 38, "dynamite:owned", "dynamite")]
    [InlineData(TimberbornQaFieldTargetSelectors.Detonator, 39, "detonator:owned", "detonator")]
    [InlineData(TimberbornQaFieldTargetSelectors.Tunnel, 40, "tunnel:owned", "tunnel")]
    public void QueueQaDeltaStimulusDirectConsequenceSelectorsTargetPlacedCells(
        string selector,
        int expectedCellIndex,
        string expectedStableId,
        string expectedKind)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            },
            new TimberbornBuildingAdapter().CreateNonBurnableSource(3, 3, 1) with
            {
                CompanionTargetId = 88u,
            },
            new TimberbornBuildingAdapter().CreateNonBurnableSource(0, 4, 1) with
            {
                CompanionTargetId = 99u,
            });
        RecordingExplosiveInfrastructureTargetApi explosiveApi = new(
            new TimberbornExplosiveInfrastructureTarget(
                "dynamite:owned",
                TimberbornExplosiveInfrastructureKind.Dynamite,
                38,
                Depth: 3,
                CanTriggerNative: true));
        RecordingDetonatorFireSafetyTargetApi detonatorApi = new(
            new TimberbornDetonatorFireSafetyTarget(
                "detonator:owned",
                39,
                CanDisable: true,
                CanPreserveAutomationState: true));
        RecordingTunnelFireTargetApi tunnelApi = new(
            new TimberbornTunnelFireTarget(
                "tunnel:owned",
                40,
                BottomLevel: 1,
                CanMarkUnstable: true,
                CanExplodeNative: true,
                CanRecover: false));

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            selector,
            explosiveInfrastructureTargetApi: explosiveApi,
            detonatorFireSafetyTargetApi: detonatorApi,
            tunnelFireTargetApi: tunnelApi);

        Assert.Equal(expectedCellIndex, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Infrastructure, result.MaterialClass);
        Assert.Equal(expectedKind, result.DirectTargetKind);
        Assert.Equal(expectedStableId, result.DirectTargetStableId);
        Assert.True(result.DirectTargetScannedCellCount > 0);
        Assert.Equal((byte)15, result.SetHeat);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        FireSimChange primeChange = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(expectedCellIndex, primeChange.CellIndex);
        Assert.Null(primeChange.SetWater);
        Assert.Equal((byte)15, primeChange.SetFuel);
        Assert.Equal((byte)15, primeChange.SetHeat);
        Assert.Equal((byte)3, primeChange.SetFlammability);
        Assert.Null(primeChange.SetBurningLevel);
        Assert.Null(primeChange.SetTerrain);
        Assert.Equal(0, explosiveApi.NativeTriggerCallCount);
        Assert.Equal(0, detonatorApi.DisableCallCount);
        Assert.Equal(0, tunnelApi.ExplodeCallCount);

        fireSystem.Tick();
        fireSystem.Tick();

        Assert.Equal(2, simulator.RegisteredChanges.Count);
        Assert.Equal(expectedCellIndex, simulator.RegisteredChanges[1].CellIndex);
        Assert.Equal((byte)14, simulator.RegisteredChanges[1].SetFuel);
        Assert.Equal((byte)15, simulator.RegisteredChanges[1].SetHeat);
    }

    [Fact]
    public void QueueQaDeltaStimulusDetonatorAcceptsDynamiteControlFallbackTarget()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(3, 3, 1) with
            {
                CompanionTargetId = 88u,
            });
        string stableId = $"{TimberbornDetonatorFireSafetyStableIds.DynamiteControlPrefix}owned";
        RecordingDetonatorFireSafetyTargetApi detonatorApi = new(
            new TimberbornDetonatorFireSafetyTarget(
                stableId,
                39,
                CanDisable: true,
                CanPreserveAutomationState: true));

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Detonator,
            explosiveInfrastructureTargetApi: new RecordingExplosiveInfrastructureTargetApi(),
            detonatorFireSafetyTargetApi: detonatorApi,
            tunnelFireTargetApi: new RecordingTunnelFireTargetApi());

        Assert.Equal(39, result.CellIndex);
        Assert.Equal("detonator", result.DirectTargetKind);
        Assert.Equal(stableId, result.DirectTargetStableId);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(0, detonatorApi.DisableCallCount);
    }

    [Theory]
    [InlineData(TimberbornQaFieldTargetSelectors.Dynamite)]
    [InlineData(TimberbornQaFieldTargetSelectors.Detonator)]
    [InlineData(TimberbornQaFieldTargetSelectors.Tunnel)]
    public void QueueQaDeltaStimulusDirectConsequenceSelectorsRequirePlacedTargets(string selector)
    {
        RecordingFireSimulator simulator = new(width: 2, height: 2, depth: 1);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(0, 0, 0));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            fireSystem.Qa.QueueQaDeltaStimulus(
                selector,
                explosiveInfrastructureTargetApi: new RecordingExplosiveInfrastructureTargetApi(),
                detonatorFireSafetyTargetApi: new RecordingDetonatorFireSafetyTargetApi(),
                tunnelFireTargetApi: new RecordingTunnelFireTargetApi()));

        Assert.Contains($"No placed Timberborn target was found for QA selector '{selector}'", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
    }

    [Theory]
    [InlineData(
        TimberbornQaFieldTargetSelectors.Detonator,
        TimberbornDetonatorFireSafetyStableIds.UnavailablePrefix + "0")]
    [InlineData(TimberbornQaFieldTargetSelectors.Tunnel, "tunnel-unavailable:0")]
    public void QueueQaDeltaStimulusDirectConsequenceSelectorsRejectUnavailablePseudoTargets(
        string selector,
        string stableId)
    {
        RecordingFireSimulator simulator = new(width: 2, height: 2, depth: 1);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(0, 0, 0));
        RecordingDetonatorFireSafetyTargetApi detonatorApi = new(
            new TimberbornDetonatorFireSafetyTarget(
                stableId,
                CellIndex: 0,
                CanDisable: false,
                CanPreserveAutomationState: false));
        RecordingTunnelFireTargetApi tunnelApi = new(
            new TimberbornTunnelFireTarget(
                stableId,
                CellIndex: 0,
                BottomLevel: 0,
                CanMarkUnstable: false,
                CanExplodeNative: false,
                CanRecover: false));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            fireSystem.Qa.QueueQaDeltaStimulus(
                selector,
                explosiveInfrastructureTargetApi: new RecordingExplosiveInfrastructureTargetApi(),
                detonatorFireSafetyTargetApi: detonatorApi,
                tunnelFireTargetApi: tunnelApi));

        Assert.Contains($"No placed Timberborn target was found for QA selector '{selector}'", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
        Assert.Equal(0, detonatorApi.DisableCallCount);
        Assert.Equal(0, tunnelApi.ExplodeCallCount);
    }

    [Fact]
    public void QueueQaSelectedTreeDeltaStimulusRegistersSelectedImportedTreeHeatChange()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(1, 1, 0, materialTargetId: 11u),
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaSelectedTreeDeltaStimulus(
            new RecordingSelectedTreeTargetProvider(38));

        Assert.Equal(TimberbornQaFieldTargetSelectors.SelectedTree, result.TargetSelector);
        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Contains(simulator.RegisteredChanges, static change => change.CellIndex == 38);
        Assert.All(simulator.RegisteredChanges, static change =>
        {
            Assert.Equal((byte)15, change.SetHeat);
            Assert.Null(change.SetFuel);
            Assert.Null(change.SetFlammability);
            Assert.Null(change.SetBurningLevel);
            Assert.Null(change.SetTerrain);
            Assert.Null(change.SetWater);
        });
        Assert.Equal(simulator.RegisteredChanges.Count, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaSelectedTreeDeltaStimulusPegsHeatAcrossIgnitionBuildupTicks()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        fireSystem.Qa.QueueQaSelectedTreeDeltaStimulus(new RecordingSelectedTreeTargetProvider(38));

        Assert.Single(simulator.RegisteredChanges);

        fireSystem.Tick();
        Assert.Single(simulator.RegisteredChanges);

        Enumerable.Range(0, 11).ToList().ForEach(_ => fireSystem.Tick());
        Assert.Equal(12, simulator.RegisteredChanges.Count);

        fireSystem.Tick();
        Assert.Equal(12, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, static change =>
        {
            Assert.Equal(38, change.CellIndex);
            Assert.Equal((byte)15, change.SetHeat);
        });
    }

    [Fact]
    public void QueueQaSelectedTreeDeltaStimulusUsesExplicitIgnitionDuration()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));
        Assert.True(fireSystem.TryApplyPreset(new TimberbornFireSimParameterPreset(
            "custom-duration", FireSimParameters.Default, SustainedIgnitionDispatchTicks: 72)));

        fireSystem.Qa.QueueQaSelectedTreeDeltaStimulus(new RecordingSelectedTreeTargetProvider(38));

        Enumerable.Range(0, 72).ToList().ForEach(_ => fireSystem.Tick());
        Assert.Equal(72, simulator.RegisteredChanges.Count);

        fireSystem.Tick();
        Assert.Equal(72, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, static change =>
        {
            Assert.Equal(38, change.CellIndex);
            Assert.Equal((byte)15, change.SetHeat);
        });
    }

    [Fact]
    public void DisabledQaDeltaStimulusFailsWithoutQueuingExternalChange()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            WildfireEnabled: false,
            Width: 8,
            Height: 6,
            Depth: 4,
            TickCount: 12,
            QueuedChangeCount: 0,
            LastDeltaCount: 0);
        RecordingStateProvider stateProvider = new(state);
        RecordingDeltaStimulus deltaStimulus = new(
            new TimberbornQaDeltaStimulusResult(TimberbornQaFieldTargetSelectors.Default, 91, 3, 4, 2, WildfireMaterialClass.Tree, 77u, 498, 15, 1));
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(stateProvider, deltaStimulus, logSink, access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-delta-stimulus");

        Assert.False(result.Success);
        Assert.Equal("failure", result.Status);
        Assert.Equal("wildfire_disabled", result.Message);
        Assert.Equal(0, deltaStimulus.CallCount);
        Assert.Equal(1, stateProvider.CallCount);
        Assert.Contains("wildfire_enabled=false", result.ResultToken);
        Assert.Contains("loaded_game_ready=false", result.ResultToken);
        Assert.Contains(result.ResultToken, logSink.WarningMessages);
    }

    [Fact]
    public void QueueBuildingBurnoutQaStimulusRegistersOnlyTargetedFieldChanges()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));
        RecordingBuildingBurnoutTargetProvider targetProvider = new(
            new TimberbornQaBuildingBurnoutStimulusTarget(38, 2, 3, 1, 39));

        TimberbornQaBuildingBurnoutStimulusResult result =
            fireSystem.Qa.QueueBuildingBurnoutQaStimulus(targetProvider);

        Assert.Equal(new TimberbornQaBuildingBurnoutStimulusResult(38, 2, 3, 1, 39, 15, 0, 2), result);
        Assert.Equal(1, targetProvider.CallCount);
        Assert.Equal([new FireGrid(4, 6, 2)], targetProvider.Grids);
        Assert.Equal(2, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, change =>
        {
            Assert.Equal(38, change.CellIndex);
            Assert.Null(change.AddHeat);
            Assert.Null(change.AddFuel);
            Assert.Null(change.SetWater);
            Assert.Null(change.SetFlammability);
            Assert.Null(change.SetBurningLevel);
            Assert.Null(change.SetTerrain);
            Assert.Null(change.SetCell);
        });
        Assert.Equal((byte)15, simulator.RegisteredChanges[0].SetHeat);
        Assert.Equal((byte)0, simulator.RegisteredChanges[1].SetFuel);
        Assert.Equal(2, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueWaterSuppressionQaStimulusRegistersExactlyOneBoundSetWaterChange()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaWaterSuppressionStimulusResult result =
            fireSystem.Qa.QueueWaterSuppressionQaStimulus();

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal((byte)3, result.SetWater);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Equal((byte)3, change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Null(change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Theory]
    [InlineData("clean", 0, 0, false)]
    [InlineData("tainted", 7, 1, true)]
    public void QueueAshWaterQaStimulusRegistersBoundAshAndWaterOnOneImportedTarget(
        string target,
        byte ashContamination,
        int expectedWaterTaintAttempts,
        bool expectedWaterTaint)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaAshWaterStimulusResult result = fireSystem.Qa.QueueAshWaterQaStimulus(target);

        Assert.Equal(target, result.Target);
        Assert.Equal(target, result.AshQuality);
        Assert.Equal(38, result.CellIndex);
        Assert.Equal(2, result.X);
        Assert.Equal(3, result.Y);
        Assert.Equal(1, result.Z);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal((byte)3, result.SetAsh);
        Assert.Equal(ashContamination, result.SetAshContamination);
        Assert.Equal((byte)3, result.SetWater);
        Assert.Equal(1, result.QueuedAshChangeCount);
        Assert.Equal(1, result.QueuedWaterChangeCount);
        Assert.Equal(expectedWaterTaintAttempts, result.ExpectedWaterTaintAttemptCount);
        Assert.Equal(expectedWaterTaint, result.ExpectedWaterTaint);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Equal((byte)3, change.SetAsh);
        Assert.Equal(ashContamination, change.SetAshContamination);
        Assert.Equal((byte)3, change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Null(change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueWaterSuppressionQaStimulusTargetsContaminatedTreeWithoutDecontamination()
    {
        RecordingFireSimulator simulator = new(width: 2, height: 1, depth: 1);
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            terrainAdapter.CreateSource(0, 0, 0, isSolid: true),
            resourceAdapter.CreateTreeSource(0, 0, 0, materialTargetId: 1u),
            terrainAdapter.CreateSource(1, 0, 0, isSolid: true, soilContamination: 7),
            resourceAdapter.CreateTreeSource(1, 0, 0, materialTargetId: 2u));

        TimberbornQaWaterSuppressionStimulusResult result =
            fireSystem.Qa.QueueWaterSuppressionQaStimulus(TimberbornQaFieldTargetSelectors.ContaminatedTree);

        Assert.Equal(1, result.CellIndex);
        Assert.Equal((byte)7, result.TargetSoilContamination);
        Assert.True(result.IsAffectedCellContaminated);
        Assert.False(result.IsContaminatedSuppressionInput);
        Assert.False(result.IsBadwaterSuppressionInput);
        Assert.Equal(1, fireSystem.ContaminationFireSummary.ContaminatedAffectedMapCellCount);
        Assert.Equal(0, fireSystem.ContaminationFireSummary.ContaminatedWaterSuppressionInputCellCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(1, change.CellIndex);
        Assert.Equal((byte)3, change.SetWater);
    }

    [Theory]
    [InlineData("low", 37, 1, 3, 1, 4)]
    [InlineData("medium", 38, 2, 3, 1, 9)]
    [InlineData("high", 39, 3, 3, 1, 15)]
    public void QueueBurnDurationQaStimulusSchedulesSustainedNamedBoundHeatChanges(
        string target,
        int expectedCellIndex,
        int expectedX,
        int expectedY,
        int expectedZ,
        byte expectedFuel)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4),
            CreateBurnDurationSource(2, 3, 1, 9),
            CreateBurnDurationSource(3, 3, 1, 15));

        TimberbornQaBurnDurationStimulusResult result =
            fireSystem.Qa.QueueBurnDurationQaStimulus(target);

        Assert.Equal(expectedCellIndex, result.CellIndex);
        Assert.Equal(expectedX, result.X);
        Assert.Equal(expectedY, result.Y);
        Assert.Equal(expectedZ, result.Z);
        Assert.Equal(expectedFuel, result.InitialFuel);
        Assert.Equal((byte)15, result.SetHeat);
        Assert.Equal(12, result.SustainedHeatTicks);
        Assert.Equal(12, result.QueuedHeatChangeCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(expectedCellIndex, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Null(change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(target, fireSystem.Qa.BurnDurationProofState.Target);
        Assert.Equal(expectedFuel, fireSystem.Qa.BurnDurationProofState.InitialFuel);
        Assert.Equal(12, fireSystem.Qa.BurnDurationProofState.SustainedHeatTicks);
        Assert.Equal(0, fireSystem.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.False(fireSystem.Qa.BurnDurationProofState.SustainedHeatComplete);
        Assert.Equal("queued", fireSystem.Qa.BurnDurationProofState.Status);
    }

    [Fact]
    public void BurnDurationQaStimulusPegsMaxHeatForTwelveSuccessfulDispatches()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));

        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        Enumerable.Range(0, 12)
            .ToList()
            .ForEach(_ => fireSystem.Tick());

        Assert.Equal(12, simulator.RegisteredChanges.Count);
        simulator.RegisteredChanges
            .ForEach(change =>
            {
                Assert.Equal(37, change.CellIndex);
                Assert.Equal((byte)15, change.SetHeat);
                Assert.Null(change.SetFuel);
                Assert.Null(change.SetWater);
            });
        Assert.Equal(12, fireSystem.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.True(fireSystem.Qa.BurnDurationProofState.SustainedHeatComplete);
    }

    [Fact]
    public void BurnDurationQaProofRecordsStartDepletionAndElapsedTicksFromSimulatorDeltas()
    {
        ushort coldCell = PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 0, terrain: 1, burningLevel: 0);
        ushort burningFuel4 = PackedCell.Pack(fuel: 4, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 1);
        ushort burningFuel3 = PackedCell.Pack(fuel: 3, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 1);
        ushort depletedCell = PackedCell.Pack(fuel: 0, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 0);
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, coldCell, burningFuel4)], Tick: 5));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, burningFuel4, burningFuel3)], Tick: 6));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, burningFuel3, depletedCell)], Tick: 7));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));

        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        fireSystem.Tick();
        fireSystem.Tick();
        fireSystem.Tick();

        TimberbornQaBurnDurationProofState proof = fireSystem.Qa.BurnDurationProofState;
        Assert.Equal("low", proof.Target);
        Assert.Equal(37, proof.CellIndex);
        Assert.Equal(4, proof.InitialFuel);
        Assert.Equal(5u, proof.BurnStartTick);
        Assert.Equal(7u, proof.DepletionTick);
        Assert.Equal(3u, proof.ElapsedBurnTicks);
        Assert.False(proof.TimedOut);
        Assert.Equal("depleted", proof.Status);
    }

    [Fact]
    public void BurnDurationQaProofRecordsLowFuelDepletionBehindSustainedHeatDelta()
    {
        ushort lowFuelWetCrop = PackedCell.Pack(fuel: 4, heat: 12, flammability: 2, water: 1, terrain: 1, burningLevel: 0);
        ushort heatPeggedLowFuelCrop = PackedCell.SetBurningLevel(PackedCell.SetHeat(lowFuelWetCrop, 15), 1);
        ushort depletedCrop = PackedCell.Pack(fuel: 0, heat: 11, flammability: 2, water: 0, terrain: 1, burningLevel: 0);
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        simulator.TickResults.Enqueue(new GpuFireStepResult(
            [
                new CellDelta(37, lowFuelWetCrop, heatPeggedLowFuelCrop),
                new CellDelta(37, heatPeggedLowFuelCrop, depletedCrop),
            ],
            Tick: 33));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));

        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        fireSystem.Tick();

        TimberbornQaBurnDurationProofState proof = fireSystem.Qa.BurnDurationProofState;
        Assert.Equal("low", proof.Target);
        Assert.Equal(37, proof.CellIndex);
        Assert.Equal(33u, proof.BurnStartTick);
        Assert.Equal(33u, proof.DepletionTick);
        Assert.Equal(1u, proof.ElapsedBurnTicks);
        Assert.False(proof.TimedOut);
        Assert.Equal("depleted", proof.Status);
    }

    [Fact]
    public void BurnDurationQaProofRecordsLowFuelDepletionBeforeSustainedHeatDelta()
    {
        ushort lowFuelWetCrop = PackedCell.Pack(fuel: 4, heat: 12, flammability: 2, water: 1, terrain: 1, burningLevel: 0);
        ushort heatPeggedLowFuelCrop = PackedCell.SetBurningLevel(PackedCell.SetHeat(lowFuelWetCrop, 15), 1);
        ushort depletedCrop = PackedCell.Pack(fuel: 0, heat: 11, flammability: 2, water: 0, terrain: 1, burningLevel: 0);
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        simulator.TickResults.Enqueue(new GpuFireStepResult(
            [
                new CellDelta(37, heatPeggedLowFuelCrop, depletedCrop),
                new CellDelta(37, lowFuelWetCrop, heatPeggedLowFuelCrop),
            ],
            Tick: 33));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));

        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        fireSystem.Tick();

        TimberbornQaBurnDurationProofState proof = fireSystem.Qa.BurnDurationProofState;
        Assert.Equal("low", proof.Target);
        Assert.Equal(37, proof.CellIndex);
        Assert.Equal(33u, proof.BurnStartTick);
        Assert.Equal(33u, proof.DepletionTick);
        Assert.Equal(1u, proof.ElapsedBurnTicks);
        Assert.False(proof.TimedOut);
        Assert.Equal("depleted", proof.Status);
    }

    [Fact]
    public void BurnDurationQaProofReportsTimeoutWhenTargetDoesNotDeplete()
    {
        ushort coldCell = PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 0, terrain: 1, burningLevel: 0);
        ushort burningFuel9 = PackedCell.Pack(fuel: 9, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 1);
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(38, coldCell, burningFuel9)], Tick: 10));
        simulator.TickResults.Enqueue(new GpuFireStepResult([], Tick: 74));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(2, 3, 1, 9));

        fireSystem.Qa.QueueBurnDurationQaStimulus("medium");
        fireSystem.Tick();
        fireSystem.Tick();

        TimberbornQaBurnDurationProofState proof = fireSystem.Qa.BurnDurationProofState;
        Assert.Equal("medium", proof.Target);
        Assert.Equal(10u, proof.BurnStartTick);
        Assert.Null(proof.DepletionTick);
        Assert.Equal(65u, proof.ElapsedBurnTicks);
        Assert.True(proof.TimedOut);
        Assert.Equal("no_depletion_timeout", proof.Status);
    }

    [Fact]
    public void WaterSuppressionQaStimulusAppliesOnNextCadenceDispatchTick()
    {
        ushort burningCell = PackedCell.Pack(fuel: 15, heat: 15, flammability: 1, water: 0, terrain: 1, burningLevel: 1);
        ushort wetCell = PackedCell.SetWater(burningCell, 3);
        RecordingFireSimulator simulator = new(width: 1, height: 1, depth: 1);
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(0, burningCell, wetCell)], Tick: 1));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(0, 0, 0, materialTargetId: 77u));
        TimberbornFixedCadenceFireDispatcher dispatcher = new(
            fireSystem,
            TimberbornFireCadence.FromSeconds(1),
            NullTimberbornFireLogSink.Instance);

        fireSystem.Qa.QueueWaterSuppressionQaStimulus();
        TimberbornFireDispatchResult waiting = dispatcher.Update(
            new TimberbornFireUpdate(1, TimeSpan.FromMilliseconds(500)));

        Assert.False(waiting.DidDispatch);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(0, simulator.TickCallCount);
        Assert.Equal(0u, fireSystem.LastTick);
        Assert.Equal(0, fireSystem.LastDeltaCount);

        TimberbornFireDispatchResult dispatched = dispatcher.Update(
            new TimberbornFireUpdate(2, TimeSpan.FromMilliseconds(500)));

        Assert.True(dispatched.DidDispatch);
        Assert.Equal(1, simulator.TickCallCount);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(1u, fireSystem.LastTick);
        Assert.Equal(1, fireSystem.LastDeltaCount);
        Assert.True(dispatched.Step.HasValue);
        Assert.Equal([new CellDelta(0, burningCell, wetCell)], dispatched.Step.Value.Deltas);
    }

    [Fact]
    public void DisabledDispatcherSkipsTicksAndDoesNotAccumulateCatchUpElapsed()
    {
        RecordingFireSimulator simulator = new(width: 1, height: 1, depth: 1);
        RecordingFireLogSink logSink = new();
        bool isEnabled = false;
        TimberbornFireSystem fireSystem = new(
            simulator,
            new TimberbornFireCellMapper(),
            logSink);
        TimberbornFixedCadenceFireDispatcher dispatcher = new(
            fireSystem,
            TimberbornFireCadence.FromSeconds(1),
            logSink,
            () => isEnabled);

        TimberbornFireDispatchResult disabled = dispatcher.Update(
            new TimberbornFireUpdate(1, TimeSpan.FromSeconds(5)));
        isEnabled = true;
        TimberbornFireDispatchResult waiting = dispatcher.Update(
            new TimberbornFireUpdate(2, TimeSpan.FromMilliseconds(500)));

        Assert.False(disabled.DidDispatch);
        Assert.Equal("wildfire-disabled", disabled.Reason);
        Assert.False(waiting.DidDispatch);
        Assert.Equal("cadence-not-reached", waiting.Reason);
        Assert.Equal(0, simulator.TickCallCount);
        Assert.Contains(
            "wildfire_timberborn_dispatch_skipped_disabled game_update_id=1",
            logSink.InfoMessages);
    }

    [Fact]
    public void TimberbornRuntimeAutoDispatchGuardDisablesLargeLiveMaps()
    {
        FireGrid largeValidationMap = new(256, 256, 23);

        Assert.True(TimberbornAutoDispatchPolicy.IsAllowedCellCount(largeValidationMap.CellCount));
        Assert.True(TimberbornAutoDispatchPolicy.IsAllowedCellCount(TimberbornAutoDispatchPolicy.CellLimit));
        Assert.False(TimberbornAutoDispatchPolicy.IsAllowedCellCount(TimberbornAutoDispatchPolicy.CellLimit + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TimberbornAutoDispatchPolicy.IsAllowedCellCount(-1));
    }

    [Fact]
    public void FindBuildingBurnoutQaTargetSkipsUnusableCellsAndReportsScannedCount()
    {
        FireGrid grid = new(4, 3, 2);

        TimberbornQaBuildingBurnoutStimulusTarget result =
            TimberbornQaBuildingBurnoutStimulusTargets.FindFirstUsableTarget(
                grid,
                cell => cell == (1, 0, 1) || cell == (2, 0, 1));

        Assert.Equal(new TimberbornQaBuildingBurnoutStimulusTarget(13, 1, 0, 1, 14), result);
    }

    [Fact]
    public void FindBuildingBurnoutQaTargetThrowsWhenNoUsableCellExists()
    {
        FireGrid grid = new(2, 2, 1);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            TimberbornQaBuildingBurnoutStimulusTargets.FindFirstUsableTarget(
                grid,
                static _ => false));

        Assert.Contains("No unpaused pausable Timberborn building cell", exception.Message);
    }

    [Fact]
    public void UnknownCommandFailsWithoutQueryingStateProvider()
    {
        RecordingStateProvider stateProvider = new(
            new TimberbornQaCommandState(IsSimulatorIntegrated: true, TickCount: 99));
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(stateProvider, logSink);

        TimberbornQaCommandResult result = bridge.Execute("ignite");

        Assert.False(result.Success);
        Assert.Equal("ignite", result.Command);
        Assert.Equal("failure", result.Status);
        Assert.Equal(TimberbornQaCommandState.Placeholder, result.State);
        Assert.Equal(0, stateProvider.CallCount);
        Assert.Contains("Unknown command 'ignite'.", result.Message);
        Assert.Contains(result.ResultToken, logSink.WarningMessages);
    }

    [Theory]
    [InlineData("status;tick")]
    [InlineData("status()")]
    [InlineData("eval")]
    public void DynamicLookingInputIsRejectedAsUnknownCommand(string command)
    {
        RecordingStateProvider stateProvider = new(TimberbornQaCommandState.Placeholder);
        TimberbornQaCommandBridge bridge = new(stateProvider, new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute(command);

        Assert.False(result.Success);
        Assert.Equal(command, result.Command);
        Assert.Equal(0, stateProvider.CallCount);
    }

    [Theory]
    [InlineData("qa-delta-stimulus unknown")]
    [InlineData("qa-delta-stimulus 1 2 3")]
    [InlineData("qa-building-burnout-stimulus target=1")]
    [InlineData("qa-water-suppression-stimulus unknown")]
    [InlineData("qa-water-suppression-stimulus x=1 y=2")]
    [InlineData("qa-ash-water-stimulus unknown")]
    [InlineData("qa-ash-water-stimulus x=1 y=2")]
    [InlineData("qa-burn-duration-stimulus x=1 y=2")]
    [InlineData("qa-burn-duration-stimulus extreme")]
    public void SimulatorChangeCommandsRejectArguments(string command)
    {
        RecordingStateProvider stateProvider = new(TimberbornQaCommandState.Placeholder);
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            new RecordingDeltaStimulus(
                new TimberbornQaDeltaStimulusResult(TimberbornQaFieldTargetSelectors.Default, 0, 0, 0, 0, WildfireMaterialClass.Tree, 1u, 1, 15, 1)),
            new RecordingBuildingBurnoutStimulus(
                new TimberbornQaBuildingBurnoutStimulusResult(0, 0, 0, 0, 1, 15, 0, 2)),
            new RecordingWaterSuppressionStimulus(
                new TimberbornQaWaterSuppressionStimulusResult(TimberbornQaFieldTargetSelectors.Default, 0, 0, 0, 0, WildfireMaterialClass.Tree, 1u, 1, 3, 1)),
            new RecordingBurnDurationStimulus(
                new TimberbornQaBurnDurationStimulusResult(
                    "low",
                    0,
                    0,
                    0,
                    0,
                    WildfireMaterialClass.Tree,
                    1u,
                    1,
                    4,
                    15,
                    64,
                    12,
                    12)),
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            new RecordingLogSink(),
            ashWaterStimulus: new RecordingAshWaterStimulus(
                new TimberbornQaAshWaterStimulusResult(
                    TimberbornQaAshWaterStimulusTargets.Clean,
                    TimberbornQaAshWaterStimulusTargets.Clean,
                    0,
                    0,
                    0,
                    0,
                    WildfireMaterialClass.Tree,
                    1u,
                    1,
                    3,
                    0,
                    3,
                    1,
                    1,
                    0,
                    ExpectedWaterTaint: false)),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute(command);

        Assert.False(result.Success);
        Assert.Equal("failure", result.Status);
        Assert.Contains("does not accept arguments", result.Message);
        Assert.Equal(0, stateProvider.CallCount);
    }

    [Fact]
    public void ResultTokenIncludesQaStateFields()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            VisualIntensityPercent: 150,
            VisualDebugVisibility: "safeoverlay",
            VisualDebugOverlayEnabled: true,
            Width: 4,
            Height: 5,
            Depth: 6,
            TickCount: 7,
            QueuedChangeCount: 8,
            LastDeltaCount: 9,
            LastDeltaConsumerChangedCellCount: 10,
            LastDeltaConsumerDebugVisualUpdatedCellCount: 11,
            LastDeltaConsumerDebugVisualCellCount: 12,
            LastDeltaConsumerStartedBurningCount: 13,
            LastDeltaConsumerFuelDepletedCount: 14,
            LastDeltaConsumerWaterChangedCount: 15,
            LastPositiveWaterChangedTick: 16,
            LastPositiveWaterChangedCount: 17,
            LastDeltaConsumerVisualEffectEventCount: 18,
            LastDeltaConsumerVisualEffectFailureCount: 30,
            LastDeltaConsumerGameplayConsequenceCount: 19,
            LastDeltaConsumerBuildingBurnoutConsideredDeltaCount: 20,
            LastDeltaConsumerBuildingBurnoutMatchedCellCount: 21,
            LastDeltaConsumerBuildingBurnoutAppliedConsequenceCount: 22,
            LastDeltaConsumerStructureBurnDamageRollbackConsideredDeltaCount: 82,
            LastDeltaConsumerStructureBurnDamageRollbackMatchedStructureCellCount: 83,
            LastDeltaConsumerStructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount: 84,
            LastDeltaConsumerStructureBurnDamageRollbackZeroBurnableCapacityTargetCount: 85,
            LastDeltaConsumerStructureBurnDamageRollbackMaterialValueLost: 86,
            LastDeltaConsumerStructureBurnDamageRollbackClosedStructureCount: 87,
            LastDeltaConsumerStructureBurnDamageRollbackRepairBlockedCount: 88,
            LastDeltaConsumerStructureBurnDamageRollbackRepairEligibleCount: 89,
            LastDeltaConsumerStructureBurnDamageRollbackScorchedStageCount: 90,
            LastDeltaConsumerStructureBurnDamageRollbackPartialConstructionStageCount: 91,
            LastDeltaConsumerStructureBurnDamageRollbackUnfinishedStageCount: 92,
            LastDeltaConsumerStructureBurnDamageRollbackVisualRollbackAppliedCount: 93,
            LastDeltaConsumerStructureBurnDamageRollbackConstructionPhaseEnteredCount: 94,
            LastDeltaConsumerStructureBurnDamageRollbackTotalDamageApplied: 97,
            LastDeltaConsumerBurnDamageConsideredCellCount: 98,
            LastDeltaConsumerBurnDamageDamageCandidateCellCount: 99,
            LastDeltaConsumerBurnDamageResolvedTargetCellCount: 100,
            LastDeltaConsumerBurnDamageUnresolvedCellCount: 101,
            LastDeltaConsumerBurnDamageDuplicateCellSuppressedCount: 102,
            LastDeltaConsumerBurnDamageAppliedTargetCount: 103,
            LastDeltaConsumerBurnDamageTotalDamageApplied: 104,
            LastDeltaConsumerBurnDamagePersistenceWriteCount: 105,
            LastPositiveBuildingBurnoutAppliedTick: 40,
            LastPositiveBuildingBurnoutAppliedCount: 41,
            LastPositiveBurnDamageAppliedTick: 106,
            LastPositiveBurnDamageAppliedTargetCount: 107,
            LastPositiveBurnDamageTotalDamageApplied: 108,
            LastPositiveStructureBurnDamageRollbackTick: 109,
            LastPositiveStructureBurnDamageRollbackUnfinishedStageCount: 110,
            LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount: 111,
            LastPositiveStructureBurnDamageRollbackTotalDamageApplied: 114,
            LastDeltaConsumerAlertCount: 23,
            LastPlayerFireAlertTick: 34,
            LastPlayerFireAlertStartedFireCount: 35,
            LastPlayerFireAlertFuelSpentCount: 36,
            LastPlayerFireAlertMaxHeat: 37,
            PlayerFireAlertNotificationCount: 38,
            PlayerFireAlertPresentationFailureCount: 39,
            PlayerFireAlertNotificationSent: true,
            LastPlayerFireAlertMessage: "Wildfire alert",
            WorldConsequenceFeedbackSourceEvents: 120,
            WorldConsequenceFeedbackCoalescedEvents: 121,
            WorldConsequenceFeedbackActiveFireEvents: 122,
            StructureOnFireEventsReceived: 136,
            StructureOnFireEventsCoalesced: 137,
            StructureOnFireNotificationsSent: 138,
            StructureOnFireNotificationsThrottled: 139,
            StructureOnFirePresentationFailures: 140,
            WorldConsequenceFeedbackStructureOnFireEvents: 136,
            WorldConsequenceFeedbackBuildingDamageClosureEvents: 123,
            WorldConsequenceFeedbackPlantCropResourceLossEvents: 124,
            WorldConsequenceFeedbackBeaverDangerDeathEvents: 125,
            WorldConsequenceFeedbackAshAftermathEvents: 126,
            WorldConsequenceFeedbackNotifications: 127,
            WorldConsequenceFeedbackActiveFireNotifications: 128,
            WorldConsequenceFeedbackStructureOnFireNotifications: 138,
            WorldConsequenceFeedbackBuildingDamageClosureNotifications: 129,
            WorldConsequenceFeedbackPlantCropResourceLossNotifications: 130,
            WorldConsequenceFeedbackBeaverDangerDeathNotifications: 131,
            WorldConsequenceFeedbackAshAftermathNotifications: 132,
            WorldConsequenceFeedbackSuppressedThrottle: 133,
            WorldConsequenceFeedbackPresentationFailures: 134,
            WorldConsequenceFeedbackLogOnlyFallbacks: 135,
            WorldConsequenceFeedbackNotificationSent: true,
            WorldConsequenceFeedbackNotificationSuppressed: true,
            WorldConsequenceFeedbackPrimaryClass: "beaverdangerdeath",
            VisualFieldSurfaceBound: true,
            VisualFieldSurfaceCellCount: 24,
            VisualFieldSurfaceLastUpdatedTick: 25,
            SmokeHeightSourceSmokeCellCount: 76,
            SmokeHeightNonSourceSmokeCellCount: 77,
            SmokeHeightNonSourceGroundContactSmokeCellCount: 78,
            SmokeHeightMaxNonSourceSmokeDistanceFromSource: 79,
            BeaverFieldExposureAvailable: true,
            BeaverFieldExposureSampledBeavers: 43,
            BeaverFieldExposureExposedBeavers: 44,
            BeaverFieldExposureRespiratoryCells: 45,
            BeaverFieldExposureBurnCells: 46,
            BeaverFieldExposureContaminatedSmokeCells: 47,
            BeaverFieldExposureToxicCells: 48,
            BeaverFieldExposureSteamCells: 49,
            BeaverFieldExposureTaintedAftermathCells: 50,
            BeaverFieldExposureSkippedNoPositionApi: 51,
            BeaverFieldExposureSkippedBoundedSampling: 52,
            BeaverFieldExposureUnavailableReason: "none",
            BeaverFieldBehaviorDispatcherEnabled: true,
            BeaverFieldBehaviorTrackedBeavers: 53,
            BeaverFieldBehaviorDecisionsEvaluated: 54,
            BeaverFieldBehaviorSmokeDecisionsApplied: 55,
            BeaverFieldBehaviorToxicSmokeDecisionsApplied: 56,
            BeaverFieldBehaviorFireHeatDecisionsApplied: 57,
            BeaverFieldBehaviorNoOpDecisionsApplied: 58,
            BeaverFieldBehaviorDecisionsSkippedCooldown: 59,
            BeaverFieldBehaviorDecisionsSkippedBatch: 60,
            BeaverFieldBehaviorFailedDecisions: 62,
            BeaverFieldBehaviorUnsupportedDecisions: 7,
            BeaverFieldBehaviorRecoveryActions: 63,
            BeaverFieldBehaviorSmokeExposedSamples: 64,
            BeaverFieldBehaviorSmokeExposureAccumulatedSamples: 65,
            BeaverFieldBehaviorSmokeCoughingEntered: 66,
            BeaverFieldBehaviorSmokeCoughingRecovered: 67,
            BeaverFieldBehaviorSmokeCoughingSlowdownsApplied: 68,
            BeaverFieldBehaviorSmokeCoughingSlowdownsRecovered: 69,
            BeaverFieldBehaviorSmokeRecoveryDecays: 71,
            BeaverFieldBehaviorSmokeChokingSlowdownsApplied: 73,
            BeaverFieldBehaviorSmokeChokingSlowdownsRecovered: 74,
            BeaverFieldBehaviorToxicSmokeExposedBeavers: 79,
            BeaverFieldBehaviorToxicSmokeExposureAccumulatedSamples: 80,
            BeaverFieldBehaviorToxicSmokeRecoveryDecays: 87,
            BeaverFieldBehaviorFireHeatExposedBeavers: 88,
            BeaverFieldBehaviorFireHeatActiveFlameContacts: 89,
            BeaverFieldBehaviorFireHeatRecoveryDecays: 104,
            BeaverFieldBehaviorPersistenceSaves: 105,
            BeaverFieldBehaviorPersistenceLoads: 106,
            BeaverFieldBehaviorLastDecisionTick: 107,
            BurnDurationProofTarget: "medium",
            BurnDurationProofTargetIndex: 42,
            BurnDurationProofTargetX: 5,
            BurnDurationProofTargetY: 6,
            BurnDurationProofTargetZ: 7,
            BurnDurationProofInitialFuel: 9,
            BurnDurationProofQueuedTick: 44,
            BurnDurationProofBurnStartTick: 45,
            BurnDurationProofDepletionTick: 60,
            BurnDurationProofElapsedBurnTicks: 16,
            BurnDurationProofTimeoutTicks: 64,
            BurnDurationProofSustainedHeatTicks: 12,
            BurnDurationProofSustainedHeatAppliedTicks: 12,
            BurnDurationProofSustainedHeatComplete: true,
            BurnDurationProofTimedOut: false,
            BurnDurationProofStatus: "depleted",
            CompatibilityProbeStatus: "degraded",
            CompatibilityProbeDegraded: true,
            CompatibilityProbeRequiredPassed: 6,
            CompatibilityProbeRequiredTotal: 6,
            CompatibilityProbeOptionalPassed: 2,
            CompatibilityProbeOptionalTotal: 4,
            CompatibilityProbeDegradedFeatures: "visual_effects,diagnostic_assets",
            FireSimPresetName: "slow-reactable",
            FireSimPresetIgnitionPoint: 5,
            FireSimPresetWaterIgnitionPenalty: 2,
            FireSimPresetFuelHeatWeight: 2,
            FireSimPresetFuelBurnDownNumerator: 1,
            FireSimPresetFuelBurnDownDenominator: 2,
            SustainedIgnitionDispatchTicks: 72,
            WorldImportTotalSources: 50,
            WorldImportTerrainSources: 44,
            WorldImportVegetationSources: 3,
            WorldImportTreeSources: 2,
            WorldImportCropSources: 1,
            WorldImportBuildingSources: 1,
            WorldImportStorageSources: 1,
            WorldImportInfrastructureSources: 1,
            WorldImportWaterSources: 0,
            WorldImportBadwaterSources: 0,
            WorldImportResolvedEmptyCells: 45,
            WorldImportResolvedTerrainCells: 1,
            WorldImportResolvedVegetationCells: 3,
            WorldImportResolvedTreeCells: 2,
            WorldImportResolvedCropCells: 1,
            WorldImportResolvedBuildingCells: 1,
            WorldImportResolvedStorageCells: 0,
            WorldImportResolvedInfrastructureCells: 0,
            WorldImportResolvedWaterCells: 0,
            WorldImportResolvedBadwaterCells: 0,
            PersistentRestoreNoLiveFuelCellsCleared: 4,
            AshFieldEntries: 4,
            AshFieldFertileCells: 2,
            AshFieldSpentCells: 1,
            AshFieldTaintedCells: 1,
            AshFieldContaminatedBurnSources: 4,
            AshFieldContaminatedAffectedCells: 5,
            AshFieldGrowthCandidateCells: 2,
            AshFieldGrowthAppliedGrowables: 1,
            AshFieldGrowthSkippedTaintedCells: 1,
            AshFieldGrowthFailedApplications: 0,
            ContaminationFireContaminatedBurnSources: 6,
            ContaminationFireContaminatedAffectedCells: 7,
            ContaminationFireContaminatedAffectedMapCells: 8,
            ContaminationFireBadwaterWaterLikeMapCells: 9,
            ContaminationFireContaminatedWaterLikeMapCells: 10,
            ContaminationFireBadwaterSuppressionInputs: 0,
            ContaminationFireContaminatedWaterSuppressionInputs: 0,
            ContaminationFireToxicSmokeCells: 48,
            ContaminationFireNativeDecontaminationAttempts: 0,
            TaintedAshPoisonCandidateCells: 1,
            TaintedAshPoisonAppliedCells: 1,
            TaintedAshPoisonOutcome: "applied",
            AshWaterWashoutCandidateAshCells: 4,
            AshWaterWashoutCleanAshWashed: 2,
            AshWaterWashoutTaintedAshWashed: 1,
            AshWaterWashoutWaterTaintAttempts: 1,
            AshWaterWashoutWaterTaintSuccesses: 0,
            AshWaterWashoutNoOpCells: 1,
            FertileAshGathererPosts: 2,
            FertileAshCollectionCandidateCells: 2,
            FertileAshCollectionReachableCells: 1,
            FertileAshCollectedGoods: 1,
            FertileAshCollectionDepletedCells: 1,
            FertileAshCollectionSkippedTaintedOrSpentCells: 2);
        TimberbornQaCommandBridge bridge = new(new RecordingStateProvider(state), new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("status");

        Assert.Contains("wildfire_command_result", result.ResultToken);
        Assert.Contains("command=status", result.ResultToken);
        Assert.Contains("success=true", result.ResultToken);
        Assert.Contains("wildfire_enabled=true", result.ResultToken);
        Assert.Contains("visual_intensity_percent=150", result.ResultToken);
        Assert.Contains("visual_debug_visibility=safeoverlay", result.ResultToken);
        Assert.Contains("visual_debug_overlay_enabled=true", result.ResultToken);
        Assert.Contains("simulator_integrated=true", result.ResultToken);
        Assert.Contains("width=4", result.ResultToken);
        Assert.Contains("height=5", result.ResultToken);
        Assert.Contains("depth=6", result.ResultToken);
        Assert.Contains("tick_count=7", result.ResultToken);
        Assert.Contains("queued_changes=8", result.ResultToken);
        Assert.Contains("last_delta_count=9", result.ResultToken);
        Assert.Contains("last_delta_consumer_changed_cells=10", result.ResultToken);
        Assert.Contains("last_delta_consumer_debug_visual_updated_cells=11", result.ResultToken);
        Assert.Contains("last_delta_consumer_debug_visual_cells=12", result.ResultToken);
        Assert.Contains("last_delta_consumer_started_burning=13", result.ResultToken);
        Assert.Contains("last_delta_consumer_fuel_depleted=14", result.ResultToken);
        Assert.Contains("last_delta_consumer_water_changed=15", result.ResultToken);
        Assert.Contains("last_positive_water_changed_tick=16", result.ResultToken);
        Assert.Contains("last_positive_water_changed_count=17", result.ResultToken);
        Assert.Contains("last_delta_consumer_visual_effect_events=18", result.ResultToken);
        Assert.Contains("last_delta_consumer_visual_effect_failures=30", result.ResultToken);
        Assert.Contains("last_delta_consumer_gameplay_consequences=19", result.ResultToken);
        Assert.Contains("last_delta_consumer_building_burnout_considered_deltas=20", result.ResultToken);
        Assert.Contains("last_delta_consumer_building_burnout_matched_cells=21", result.ResultToken);
        Assert.Contains("last_delta_consumer_building_burnout_applied_consequences=22", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_considered_deltas=82", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_matched_structure_cells=83", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_duplicate_structure_targets_suppressed=84", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_zero_burnable_capacity_targets=85", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_material_value_lost=86", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_closed_structures=87", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_repair_blocked=88", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_repair_eligible=89", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_stage_scorched=90", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_stage_partial_construction=91", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_stage_unfinished=92", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_visual_applied=93", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_construction_phase_entered=94", result.ResultToken);
        Assert.Contains("last_delta_consumer_structure_burn_damage_rollback_total_damage_applied=97", result.ResultToken);
        Assert.Contains("last_delta_consumer_burn_damage_considered_cells=98", result.ResultToken);
        Assert.Contains("last_delta_consumer_burn_damage_candidate_cells=99", result.ResultToken);
        Assert.Contains("last_delta_consumer_burn_damage_resolved_target_cells=100", result.ResultToken);
        Assert.Contains("last_delta_consumer_burn_damage_unresolved_cells=101", result.ResultToken);
        Assert.Contains("last_delta_consumer_burn_damage_duplicate_cells_suppressed=102", result.ResultToken);
        Assert.Contains("last_delta_consumer_burn_damage_applied_targets=103", result.ResultToken);
        Assert.Contains("last_delta_consumer_burn_damage_total_damage_applied=104", result.ResultToken);
        Assert.Contains("last_delta_consumer_burn_damage_persistence_writes=105", result.ResultToken);
        Assert.Contains("last_positive_building_burnout_applied_tick=40", result.ResultToken);
        Assert.Contains("last_positive_building_burnout_applied_count=41", result.ResultToken);
        Assert.Contains("last_positive_burn_damage_applied_tick=106", result.ResultToken);
        Assert.Contains("last_positive_burn_damage_applied_targets=107", result.ResultToken);
        Assert.Contains("last_positive_burn_damage_total_damage_applied=108", result.ResultToken);
        Assert.Contains("last_positive_structure_burn_damage_rollback_tick=109", result.ResultToken);
        Assert.Contains("last_positive_structure_burn_damage_rollback_stage_unfinished=110", result.ResultToken);
        Assert.Contains("last_positive_structure_burn_damage_rollback_construction_phase_entered=111", result.ResultToken);
        Assert.Contains("last_positive_structure_burn_damage_rollback_total_damage_applied=114", result.ResultToken);
        Assert.Contains("last_delta_consumer_alerts=23", result.ResultToken);
        Assert.Contains("last_player_fire_alert_tick=34", result.ResultToken);
        Assert.Contains("last_player_fire_alert_started_fires=35", result.ResultToken);
        Assert.Contains("last_player_fire_alert_fuel_spent=36", result.ResultToken);
        Assert.Contains("last_player_fire_alert_max_heat=37", result.ResultToken);
        Assert.Contains("player_fire_alert_notifications=38", result.ResultToken);
        Assert.Contains("player_fire_alert_presentation_failures=39", result.ResultToken);
        Assert.Contains("player_fire_alert_notification_sent=true", result.ResultToken);
        Assert.Contains("last_player_fire_alert_message=Wildfire_alert", result.ResultToken);
        Assert.Contains("world_consequence_feedback_source_events=120", result.ResultToken);
        Assert.Contains("world_consequence_feedback_coalesced_events=121", result.ResultToken);
        Assert.Contains("world_consequence_feedback_active_fire_events=122", result.ResultToken);
        Assert.Contains("structure_on_fire_events_received=136", result.ResultToken);
        Assert.Contains("structure_on_fire_events_coalesced=137", result.ResultToken);
        Assert.Contains("structure_on_fire_notifications_sent=138", result.ResultToken);
        Assert.Contains("structure_on_fire_notifications_throttled=139", result.ResultToken);
        Assert.Contains("structure_on_fire_presentation_failures=140", result.ResultToken);
        Assert.Contains("world_consequence_feedback_structure_on_fire_events=136", result.ResultToken);
        Assert.Contains("world_consequence_feedback_building_damage_closure_events=123", result.ResultToken);
        Assert.Contains("world_consequence_feedback_plant_crop_resource_loss_events=124", result.ResultToken);
        Assert.Contains("world_consequence_feedback_beaver_danger_death_events=125", result.ResultToken);
        Assert.Contains("world_consequence_feedback_ash_aftermath_events=126", result.ResultToken);
        Assert.Contains("world_consequence_feedback_notifications=127", result.ResultToken);
        Assert.Contains("world_consequence_feedback_active_fire_notifications=128", result.ResultToken);
        Assert.Contains("world_consequence_feedback_structure_on_fire_notifications=138", result.ResultToken);
        Assert.Contains("world_consequence_feedback_building_damage_closure_notifications=129", result.ResultToken);
        Assert.Contains("world_consequence_feedback_plant_crop_resource_loss_notifications=130", result.ResultToken);
        Assert.Contains("world_consequence_feedback_beaver_danger_death_notifications=131", result.ResultToken);
        Assert.Contains("world_consequence_feedback_ash_aftermath_notifications=132", result.ResultToken);
        Assert.Contains("world_consequence_feedback_suppressed_throttle=133", result.ResultToken);
        Assert.Contains("world_consequence_feedback_presentation_failures=134", result.ResultToken);
        Assert.Contains("world_consequence_feedback_log_only_fallbacks=135", result.ResultToken);
        Assert.Contains("world_consequence_feedback_notification_sent=true", result.ResultToken);
        Assert.Contains("world_consequence_feedback_notification_suppressed=true", result.ResultToken);
        Assert.Contains("world_consequence_feedback_primary_class=beaverdangerdeath", result.ResultToken);
        Assert.Contains("visual_field_surface_bound=true", result.ResultToken);
        Assert.Contains("visual_field_surface_cells=24", result.ResultToken);
        Assert.Contains("visual_field_surface_updated_tick=25", result.ResultToken);
        Assert.Contains("smoke_height_source_smoke_cells=76", result.ResultToken);
        Assert.Contains("smoke_height_non_source_smoke_cells=77", result.ResultToken);
        Assert.Contains("smoke_height_non_source_ground_contact_smoke_cells=78", result.ResultToken);
        Assert.Contains("smoke_height_max_non_source_smoke_distance_from_source=79", result.ResultToken);
        Assert.Contains("beaver_field_exposure_available=true", result.ResultToken);
        Assert.Contains("beaver_field_exposure_sampled_beavers=43", result.ResultToken);
        Assert.Contains("beaver_field_exposure_exposed_beavers=44", result.ResultToken);
        Assert.Contains("beaver_field_exposure_respiratory_cells=45", result.ResultToken);
        Assert.Contains("beaver_field_exposure_burn_cells=46", result.ResultToken);
        Assert.Contains("beaver_field_exposure_contaminated_smoke_cells=47", result.ResultToken);
        Assert.Contains("beaver_field_exposure_toxic_cells=48", result.ResultToken);
        Assert.Contains("beaver_field_exposure_steam_cells=49", result.ResultToken);
        Assert.Contains("beaver_field_exposure_tainted_aftermath_cells=50", result.ResultToken);
        Assert.Contains("beaver_field_exposure_skipped_no_position_api=51", result.ResultToken);
        Assert.Contains("beaver_field_exposure_skipped_bounded_sampling=52", result.ResultToken);
        Assert.Contains("beaver_field_exposure_unavailable_reason=none", result.ResultToken);
        Assert.Contains("beaver_field_behavior_dispatcher_enabled=true", result.ResultToken);
        Assert.Contains("beaver_field_behavior_tracked_beavers=53", result.ResultToken);
        Assert.Contains("beaver_field_behavior_decisions_evaluated=54", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_decisions_applied=55", result.ResultToken);
        Assert.Contains("beaver_field_behavior_toxic_smoke_decisions_applied=56", result.ResultToken);
        Assert.Contains("beaver_field_behavior_fire_heat_decisions_applied=57", result.ResultToken);
        Assert.Contains("beaver_field_behavior_unsupported_decisions=7", result.ResultToken);
        Assert.Contains("beaver_field_behavior_fire_heat_contact_basis=nearby_visual_proxy", result.ResultToken);
        Assert.Contains("beaver_field_behavior_noop_decisions_applied=58", result.ResultToken);
        Assert.Contains("beaver_field_behavior_decisions_skipped_cooldown=59", result.ResultToken);
        Assert.Contains("beaver_field_behavior_decisions_skipped_batch=60", result.ResultToken);
        Assert.Contains("beaver_field_behavior_failed_decisions=62", result.ResultToken);
        Assert.Contains("beaver_field_behavior_recovery_actions=63", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_exposed_samples=64", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_exposure_accumulated_samples=65", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_coughing_entered=66", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_coughing_recovered=67", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_coughing_slowdowns_applied=68", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_coughing_slowdowns_recovered=69", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_recovery_decays=71", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_choking_slowdowns_applied=73", result.ResultToken);
        Assert.Contains("beaver_field_behavior_smoke_choking_slowdowns_recovered=74", result.ResultToken);
        Assert.Contains("beaver_field_behavior_toxic_smoke_exposed_beavers=79", result.ResultToken);
        Assert.Contains("beaver_field_behavior_toxic_smoke_exposure_accumulated_samples=80", result.ResultToken);
        Assert.Contains("beaver_field_behavior_toxic_smoke_recovery_decays=87", result.ResultToken);
        Assert.Contains("beaver_field_behavior_fire_heat_exposed_beavers=88", result.ResultToken);
        Assert.Contains("beaver_field_behavior_fire_heat_active_flame_contacts=89", result.ResultToken);
        Assert.Contains("beaver_field_behavior_fire_heat_recovery_decays=104", result.ResultToken);
        Assert.Contains("beaver_field_behavior_persistence_saves=105", result.ResultToken);
        Assert.Contains("beaver_field_behavior_persistence_loads=106", result.ResultToken);
        Assert.Contains("beaver_field_behavior_last_decision_tick=107", result.ResultToken);
        Assert.Contains("burn_duration_proof_target=medium", result.ResultToken);
        Assert.Contains("burn_duration_proof_target_index=42", result.ResultToken);
        Assert.Contains("burn_duration_proof_target_x=5", result.ResultToken);
        Assert.Contains("burn_duration_proof_target_y=6", result.ResultToken);
        Assert.Contains("burn_duration_proof_target_z=7", result.ResultToken);
        Assert.Contains("burn_duration_proof_initial_fuel=9", result.ResultToken);
        Assert.Contains("burn_duration_proof_queued_tick=44", result.ResultToken);
        Assert.Contains("burn_duration_proof_burn_start_tick=45", result.ResultToken);
        Assert.Contains("burn_duration_proof_depletion_tick=60", result.ResultToken);
        Assert.Contains("burn_duration_proof_elapsed_burn_ticks=16", result.ResultToken);
        Assert.Contains("burn_duration_proof_timeout_ticks=64", result.ResultToken);
        Assert.Contains("burn_duration_proof_sustained_heat_ticks=12", result.ResultToken);
        Assert.Contains("burn_duration_proof_sustained_heat_applied_ticks=12", result.ResultToken);
        Assert.Contains("burn_duration_proof_sustained_heat_complete=true", result.ResultToken);
        Assert.Contains("burn_duration_proof_timed_out=false", result.ResultToken);
        Assert.Contains("burn_duration_proof_status=depleted", result.ResultToken);
        Assert.Contains("compatibility_probe_status=degraded", result.ResultToken);
        Assert.Contains("compatibility_probe_degraded=true", result.ResultToken);
        Assert.Contains("compatibility_probe_required_passed=6", result.ResultToken);
        Assert.Contains("compatibility_probe_required_total=6", result.ResultToken);
        Assert.Contains("compatibility_probe_optional_passed=2", result.ResultToken);
        Assert.Contains("compatibility_probe_optional_total=4", result.ResultToken);
        Assert.Contains("compatibility_probe_degraded_features=visual_effects,diagnostic_assets", result.ResultToken);
        Assert.Contains("fire_sim_preset=slow-reactable", result.ResultToken);
        Assert.Contains("fire_ignition_point=5", result.ResultToken);
        Assert.DoesNotContain("fire_burning_neighbor_heat_bonus", result.ResultToken);
        Assert.Contains("fire_water_ignition_penalty=2", result.ResultToken);
        Assert.Contains("fire_fuel_heat_weight=2", result.ResultToken);
        Assert.Contains("fire_fuel_burn_down=1/2", result.ResultToken);
        Assert.Contains("sustained_ignition_dispatch_ticks=72", result.ResultToken);
        Assert.Contains("world_import_total_sources=50", result.ResultToken);
        Assert.Contains("world_import_terrain_sources=44", result.ResultToken);
        Assert.Contains("world_import_vegetation_sources=3", result.ResultToken);
        Assert.Contains("world_import_tree_sources=2", result.ResultToken);
        Assert.Contains("world_import_resolved_empty_cells=45", result.ResultToken);
        Assert.Contains("world_import_resolved_vegetation_cells=3", result.ResultToken);
        Assert.Contains("world_import_resolved_tree_cells=2", result.ResultToken);
        Assert.Contains("persistent_restore_no_live_fuel_cells_cleared=4", result.ResultToken);
        Assert.Contains("ash_field_entries=4", result.ResultToken);
        Assert.Contains("ash_field_fertile_cells=2", result.ResultToken);
        Assert.Contains("ash_field_spent_cells=1", result.ResultToken);
        Assert.Contains("ash_field_tainted_cells=1", result.ResultToken);
        Assert.Contains("ash_field_contaminated_burn_sources=4", result.ResultToken);
        Assert.Contains("ash_field_contaminated_affected_cells=5", result.ResultToken);
        Assert.Contains("ash_field_growth_candidate_cells=2", result.ResultToken);
        Assert.Contains("ash_field_growth_applied_growables=1", result.ResultToken);
        Assert.Contains("ash_field_growth_skipped_tainted_cells=1", result.ResultToken);
        Assert.Contains("contamination_fire_contaminated_burn_sources=6", result.ResultToken);
        Assert.Contains("contamination_fire_contaminated_affected_cells=7", result.ResultToken);
        Assert.Contains("contamination_fire_contaminated_affected_map_cells=8", result.ResultToken);
        Assert.Contains("contamination_fire_badwater_water_like_map_cells=9", result.ResultToken);
        Assert.Contains("contamination_fire_contaminated_water_like_map_cells=10", result.ResultToken);
        Assert.Contains("contamination_fire_badwater_suppression_inputs=0", result.ResultToken);
        Assert.Contains("contamination_fire_contaminated_water_suppression_inputs=0", result.ResultToken);
        Assert.Contains("contamination_fire_toxic_smoke_cells=48", result.ResultToken);
        Assert.Contains("contamination_fire_native_decontamination_attempts=0", result.ResultToken);
        Assert.Contains("tainted_ash_poison_candidate_cells=1", result.ResultToken);
        Assert.Contains("tainted_ash_poison_applied_cells=1", result.ResultToken);
        Assert.Contains("tainted_ash_poison_outcome=applied", result.ResultToken);
        Assert.Contains("ash_water_washout_candidate_ash_cells=4", result.ResultToken);
        Assert.Contains("ash_water_washout_clean_ash_washed=2", result.ResultToken);
        Assert.Contains("ash_water_washout_tainted_ash_washed=1", result.ResultToken);
        Assert.Contains("ash_water_washout_water_taint_attempts=1", result.ResultToken);
        Assert.Contains("ash_water_washout_water_taint_successes=0", result.ResultToken);
        Assert.Contains("ash_water_washout_no_op_cells=1", result.ResultToken);
        Assert.Contains("fertile_ash_gatherer_posts=2", result.ResultToken);
        Assert.Contains("fertile_ash_collection_candidate_cells=2", result.ResultToken);
        Assert.Contains("fertile_ash_collection_reachable_cells=1", result.ResultToken);
        Assert.Contains("fertile_ash_collected_goods=1", result.ResultToken);
        Assert.Contains("fertile_ash_collection_depleted_cells=1", result.ResultToken);
        Assert.Contains("fertile_ash_collection_skipped_tainted_or_spent_cells=2", result.ResultToken);
    }

    [Fact]
    public void FailedRequiredCompatibilityProbeBlocksLoadedGameReadyToken()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            Width: 4,
            Height: 5,
            Depth: 6,
            TickCount: 7,
            CompatibilityProbeStatus: "failed",
            CompatibilityProbeDegraded: true,
            CompatibilityProbeRequiredPassed: 4,
            CompatibilityProbeRequiredTotal: 5,
            CompatibilityProbeDegradedFeatures: "compute");
        TimberbornQaCommandBridge bridge = new(new RecordingStateProvider(state), new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("qa-readiness");

        Assert.False(result.State.IsLoadedGameReady);
        Assert.Contains("loaded_game_ready=false", result.ResultToken);
        Assert.Contains("compatibility_probe_status=failed", result.ResultToken);
        Assert.Contains("compatibility_probe_degraded_features=compute", result.ResultToken);
    }

    [Fact]
    public void PlaceholderStatusTokenNamesMissingSimulatorValues()
    {
        TimberbornQaCommandBridge bridge = new(
            new RecordingStateProvider(TimberbornQaCommandState.Placeholder),
            new RecordingLogSink());

        TimberbornQaCommandResult result = bridge.Execute("status");

        Assert.Contains("simulator_integrated=false", result.ResultToken);
        Assert.Contains("tick_count=placeholder", result.ResultToken);
        Assert.Contains("queued_changes=placeholder", result.ResultToken);
        Assert.Contains("last_delta_count=placeholder", result.ResultToken);
        Assert.Contains("compatibility_probe_status=placeholder", result.ResultToken);
        Assert.Contains("compatibility_probe_required_passed=placeholder", result.ResultToken);
    }

    [Fact]
    public void FireSimParameterPresetsExposeExpectedNamedProfiles()
    {
        string[] names = TimberbornFireSimParameterPresets.All
            .Select(static preset => preset.Name)
            .ToArray();

        Assert.Equal(["default", "natural-ignition-test", "slow-reactable", "harsh", "wildfire", "conservative", "high-threshold-high-bonus"], names);
        Assert.True(TimberbornFireSimParameterPresets.TryGet("slow-reactable", out TimberbornFireSimParameterPreset? preset));
        Assert.Equal(5u, preset.Parameters.IgnitionPoint);
        Assert.Equal(1u, preset.Parameters.FireFuelBurnDownPressureNumerator);
        Assert.Equal(2u, preset.Parameters.FireFuelBurnDownPressureDenominator);
        Assert.Equal(96, preset.SustainedIgnitionDispatchTicks);
        Assert.True(TimberbornFireSimParameterPresets.TryGet("high-threshold-high-bonus", out TimberbornFireSimParameterPreset? highPreset));
        Assert.Equal(5u, highPreset.Parameters.IgnitionPoint);
        Assert.Equal(6u, highPreset.Parameters.FireFuelHeatWeight);
        Assert.Equal(0u, highPreset.Parameters.FireWaterIgnitionPenalty);
        Assert.Equal(2u, highPreset.Parameters.FireFuelBurnDownPressureNumerator);
        Assert.Equal(1u, highPreset.Parameters.FireFuelBurnDownPressureDenominator);
        Assert.True(TimberbornFireSimParameterPresets.TryGet("natural-ignition-test", out var ignitionTest));
        Assert.Equal(NaturalIgnitionParameters.Test, ignitionTest.NaturalIgnition);
        Assert.Equal(NaturalIgnitionParameters.Default, TimberbornFireSimParameterPresets.Default.NaturalIgnition);
        Assert.False(TimberbornFireSimParameterPresets.TryGet("IgnitionPoint=1", out _));
    }

    [Fact]
    public void FireSimPresetStateRejectsUnknownNamesAndKeepsCurrentPreset()
    {
        TimberbornFireSimParameterPresetState state = new();

        TimberbornQaFireSimParameterPresetResult selected =
            state.SelectFireSimParameterPreset("harsh");
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => state.SelectFireSimParameterPreset("raw=1"));

        Assert.Equal("harsh", selected.Name);
        Assert.Equal("harsh", state.CurrentPreset.Name);
        Assert.Contains("Known presets", exception.Message);
    }

    private sealed class RecordingStateProvider(TimberbornQaCommandState state) : ITimberbornQaCommandStateProvider
    {
        public int CallCount { get; private set; }

        public TimberbornQaCommandState GetState()
        {
            CallCount++;
            return state;
        }
    }

    private sealed class RecordingDeltaStimulus(TimberbornQaDeltaStimulusResult result) : ITimberbornQaDeltaStimulus
    {
        public int CallCount { get; private set; }

        public TimberbornQaDeltaStimulusResult QueueDeltaStimulus(string targetSelector)
        {
            CallCount++;
            TargetSelectors.Add(targetSelector);
            return result;
        }

        public List<string> TargetSelectors { get; } = [];
    }

    private sealed class RecordingAshCellProbe(TimberbornQaAshCellProbeResult result) : ITimberbornQaAshCellProbe
    {
        public List<int> CellIndices { get; } = [];

        public TimberbornQaAshCellProbeResult InspectAshCell(int cellIndex)
        {
            CellIndices.Add(cellIndex);
            return result;
        }
    }

    private sealed class RecordingInventoryAdjuster(TimberbornQaInventoryAdjustmentResult result)
        : ITimberbornQaInventoryAdjuster
    {
        public List<string> Profiles { get; } = [];

        public TimberbornQaInventoryAdjustmentResult AdjustInventory(string profile)
        {
            Profiles.Add(profile);
            return result;
        }
    }

    private sealed class RecordingStoredMaterialStimulus(TimberbornQaStoredMaterialStimulusResult result)
        : ITimberbornQaStoredMaterialStimulus
    {
        public List<string> Targets { get; } = [];

        public TimberbornQaStoredMaterialStimulusResult QueueStoredMaterialStimulus(string target)
        {
            Targets.Add(target);
            return result;
        }
    }

    private sealed class RecordingBuildingBurnoutStimulus(TimberbornQaBuildingBurnoutStimulusResult result)
        : ITimberbornQaBuildingBurnoutStimulus
    {
        public int CallCount { get; private set; }

        public TimberbornQaBuildingBurnoutStimulusResult QueueBuildingBurnoutStimulus()
        {
            CallCount++;
            return result;
        }
    }

    private sealed class RecordingWaterSuppressionStimulus(TimberbornQaWaterSuppressionStimulusResult result)
        : ITimberbornQaWaterSuppressionStimulus
    {
        public int CallCount { get; private set; }

        public TimberbornQaWaterSuppressionStimulusResult QueueWaterSuppressionStimulus(string targetSelector)
        {
            CallCount++;
            TargetSelectors.Add(targetSelector);
            return result;
        }

        public List<string> TargetSelectors { get; } = [];
    }

    private sealed class RecordingAshWaterStimulus(TimberbornQaAshWaterStimulusResult result)
        : ITimberbornQaAshWaterStimulus
    {
        public List<string> Targets { get; } = [];

        public TimberbornQaAshWaterStimulusResult QueueAshWaterStimulus(string target)
        {
            Targets.Add(target);
            return result;
        }
    }

    private sealed class RecordingBurnDurationStimulus(TimberbornQaBurnDurationStimulusResult result)
        : ITimberbornQaBurnDurationStimulus
    {
        public List<string> Targets { get; } = [];

        public TimberbornQaBurnDurationStimulusResult QueueBurnDurationStimulus(string target)
        {
            Targets.Add(target);
            return result;
        }
    }

    private sealed class RecordingFireSimParameterPresetSelector : ITimberbornQaFireSimParameterPresetSelector
    {
        public List<string> PresetNames { get; } = [];

        public TimberbornQaFireSimParameterPresetResult SelectFireSimParameterPreset(string presetName)
        {
            PresetNames.Add(presetName);
            return new TimberbornQaFireSimParameterPresetResult(
                presetName,
                TimberbornFireSimParameterPresets.All
                    .Single(preset => string.Equals(preset.Name, presetName, StringComparison.OrdinalIgnoreCase))
                    .Parameters);
        }
    }

    private sealed class RecordingSoilMoistureMapProbe(TimberbornQaSoilMoistureRangeResult range)
        : ITimberbornQaSoilMoistureMapProbe
    {
        public int CallCount { get; private set; }

        public TimberbornQaSoilMoistureRangeResult ScanSoilMoistureRange()
        {
            CallCount++;
            return range;
        }
    }

    private sealed class RecordingBuildingBurnoutTargetProvider(TimberbornQaBuildingBurnoutStimulusTarget target)
        : ITimberbornQaBuildingBurnoutStimulusTargetProvider
    {
        public int CallCount { get; private set; }

        public List<FireGrid> Grids { get; } = [];

        public TimberbornQaBuildingBurnoutStimulusTarget FindTarget(FireGrid grid)
        {
            CallCount++;
            Grids.Add(grid);
            return target;
        }
    }

    private sealed class RecordingExplosiveInfrastructureTargetApi(
        TimberbornExplosiveInfrastructureTarget? target = null) : ITimberbornExplosiveInfrastructureTargetApi
    {
        public int NativeTriggerCallCount { get; private set; }

        public TimberbornExplosiveInfrastructureTarget? ResolveTarget(
            TimberbornExplosiveInfrastructureConsequence consequence)
        {
            return target is not null && consequence.CellIndex == target.CellIndex
                ? target
                : null;
        }

        public TimberbornExplosiveInfrastructureNativeTriggerResult TriggerNative(
            TimberbornExplosiveInfrastructureTarget target,
            int delayTicks)
        {
            NativeTriggerCallCount++;
            return new TimberbornExplosiveInfrastructureNativeTriggerResult(
                TimberbornExplosiveInfrastructureNativeTriggerStatus.Triggered);
        }
    }

    private sealed class RecordingDetonatorFireSafetyTargetApi(
        TimberbornDetonatorFireSafetyTarget? target = null) : ITimberbornDetonatorFireSafetyTargetApi
    {
        public int DisableCallCount { get; private set; }

        public TimberbornDetonatorFireSafetyTarget? ResolveTarget(
            TimberbornDetonatorFireSafetyConsequence consequence)
        {
            return target is not null && consequence.CellIndex == target.CellIndex
                ? target
                : null;
        }

        public TimberbornDetonatorFireSafetyDisableResult DisableTarget(
            TimberbornDetonatorFireSafetyTarget target)
        {
            DisableCallCount++;
            return new TimberbornDetonatorFireSafetyDisableResult(
                TimberbornDetonatorFireSafetyDisableStatus.Disabled,
                RecoverabilityPreserved: true);
        }
    }

    private sealed class RecordingTunnelFireTargetApi(TimberbornTunnelFireTarget? target = null)
        : ITimberbornTunnelFireTargetApi
    {
        public int ExplodeCallCount { get; private set; }

        public TimberbornTunnelFireTarget? ResolveTarget(TimberbornTunnelFireConsequence consequence)
        {
            return target is not null && consequence.CellIndex == target.CellIndex
                ? target
                : null;
        }

        public TimberbornTunnelNativeExplodeResult ExplodeNative(TimberbornTunnelFireTarget target)
        {
            ExplodeCallCount++;
            return new TimberbornTunnelNativeExplodeResult(
                TimberbornTunnelNativeExplodeStatus.Applied,
                RecoverabilityPreserved: false);
        }
    }

    private sealed class RecordingLogSink : ITimberbornQaCommandLogSink
    {
        public List<string> InfoMessages { get; } = [];

        public List<string> WarningMessages { get; } = [];

        public void Info(string message)
        {
            InfoMessages.Add(message);
        }

        public void Warning(string message)
        {
            WarningMessages.Add(message);
        }
    }

    private sealed class RecordingSelectedTreeTargetProvider(int selectedCellIndex)
        : ITimberbornQaSelectedTreeTargetProvider
    {
        public TimberbornImportedFieldTarget FindSelectedTreeTarget(
            FireGrid grid,
            IReadOnlyList<TimberbornImportedFieldTarget> importedTargets)
        {
            return importedTargets
                .Where(target => target.CellIndex == selectedCellIndex)
                .Select(static target => (TimberbornImportedFieldTarget?)target)
                .FirstOrDefault() ??
                throw new InvalidOperationException("Expected selected imported target was not found.");
        }
    }

    private sealed class RecordingFireLogSink : ITimberbornFireLogSink
    {
        public List<string> InfoMessages { get; } = [];

        public List<string> WarningMessages { get; } = [];

        public void Info(string message)
        {
            InfoMessages.Add(message);
        }

        public void Warning(string message)
        {
            WarningMessages.Add(message);
        }
    }

    [Fact]
    public void ReinitializationClearsQaProofAndPendingStimuli()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornCellSource source = CreateBurnDurationSource(1, 3, 1, 4);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator, source);
        Assert.Null(fireSystem.ActiveQa);
        var controller = fireSystem.Qa;
        controller.QueueBurnDurationQaStimulus("low");
        fireSystem.Tick();
        Assert.Equal(1, controller.BurnDurationProofState.SustainedHeatAppliedTicks);

        fireSystem.Initialize(new FireGrid(4, 6, 2), new[] { source });
        simulator.RegisteredChanges.Clear();
        fireSystem.Tick();

        Assert.Empty(simulator.RegisteredChanges);
        Assert.Same(controller, fireSystem.ActiveQa);
        Assert.Equal("placeholder", controller.BurnDurationProofState.Status);
        Assert.Null(controller.QaDeltaStimulusSustainedHeatState);
    }

    [Fact]
    public void FailedDispatchDoesNotAdvanceQaProofOrDuplicateQueuedHeat()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator, CreateBurnDurationSource(1, 3, 1, 4));
        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        simulator.FailNextTick = true;

        Assert.Throws<InvalidOperationException>(() => fireSystem.Tick());
        Assert.Equal(0, fireSystem.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.Single(simulator.RegisteredChanges);

        fireSystem.Tick();

        Assert.Equal(1, fireSystem.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.Single(simulator.RegisteredChanges);
    }

    [Theory]
    [InlineData("default", 12)]
    [InlineData("slow-reactable", 96)]
    public void UserIgnitionYieldsToExternalInputsAndStillCompletesItsDuration(string presetName, int expectedDuration)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        Assert.True(TimberbornFireSimParameterPresets.TryGet(presetName, out TimberbornFireSimParameterPreset preset));
        Assert.True(fireSystem.TryApplyPreset(preset));
        FireSimChange ignition = new(1, SetHeat: 15);
        var batch = new[] { ignition };
        int duration = fireSystem.RegisterSustainedIgnitionChanges(batch, "burn_tool");
        batch[0] = new(3, SetHeat: 8); // The caller can reuse its buffer during the burn.
        fireSystem.Tick();
        fireSystem.RegisterChange(new FireSimChange(2, SetWater: 3));
        fireSystem.Tick();
        Assert.Single(simulator.RegisteredChanges, change => change == ignition);

        for (int tick = 1; tick < duration; tick++)
        {
            fireSystem.Tick();
        }
        fireSystem.Tick();

        Assert.Equal(expectedDuration, duration);
        Assert.Equal(duration, simulator.RegisteredChanges.Count(change => change == ignition));
        Assert.Null(fireSystem.ActiveQa);
        Assert.Equal("placeholder", fireSystem.Qa.BurnDurationProofState.Status);
    }

    private static TimberbornFireSystem CreateInitializedFireSystem(
        RecordingFireSimulator simulator,
        params TimberbornCellSource[] sources)
    {
        TimberbornFireSystem fireSystem = new(new RecordingFireSimulatorFactory(simulator));
        fireSystem.Initialize(new FireGrid(simulator.Width, simulator.Height, simulator.Depth), sources);
        simulator.RegisteredChanges.Clear();
        return fireSystem;
    }

    private static TimberbornCellSource CreateBurnDurationSource(int x, int y, int z, byte fuel)
    {
        return new TimberbornResourceAdapter().CreateSource(
            x,
            y,
            z,
            fuel,
            flammability: 3,
            TimberbornResourceKind.Vegetation,
            WildfireMaterialClass.Tree,
            materialTargetId: (uint)fuel);
    }

    private static TimberbornBurnDamageTargetState CreateBurnDamageState(
        string stableId,
        string specId,
        TimberbornBurnDamageTargetKind targetKind,
        byte fuelValue,
        byte flammability,
        int damageCapacity,
        int damageTaken,
        IReadOnlyList<int> ownedCellIndices)
    {
        return new TimberbornBurnDamageTargetState(
            new TimberbornBurnDamageTargetKey(stableId),
            specId,
            targetKind,
            TimberbornBurnMaterialKind.Constructed,
            damageCapacity,
            fuelValue,
            flammability,
            damageTaken,
            LastDamagedTick: 0,
            OwnedCellIndices: ownedCellIndices.ToArray(),
            MissingResourceIds: [],
            AccountedResourceIds: ["Log"]);
    }

    private static TimberbornBurnDamageTargetState CreateOrganicBurnDamageState(
        string stableId,
        string specId,
        TimberbornBurnDamageTargetKind targetKind,
        IReadOnlyList<int> ownedCellIndices,
        IReadOnlyList<string> accountedResourceIds)
    {
        return new TimberbornBurnDamageTargetState(
            new TimberbornBurnDamageTargetKey(stableId),
            specId,
            targetKind,
            TimberbornBurnMaterialKind.Organic,
            DamageCapacity: 2,
            FuelValue: 1,
            Flammability: 3,
            DamageTaken: 0,
            LastDamagedTick: 0,
            ownedCellIndices,
            MissingResourceIds: [],
            accountedResourceIds);
    }

    private sealed class RecordingFireSimulatorFactory(RecordingFireSimulator simulator) : ITimberbornFireSimulatorFactory
    {
        public IGpuFireSimulator Create(
            FireGrid grid,
            ReadOnlySpan<ushort> initialCells,
            ReadOnlySpan<WildfireMaterialField> materialFields)
        {
            Assert.Equal(simulator.Width, grid.Width);
            Assert.Equal(simulator.Height, grid.Height);
            Assert.Equal(simulator.Depth, grid.Depth);
            return simulator;
        }
    }

    private sealed class RecordingFireSimulator(int width, int height, int depth) :
        IGpuFireSimulator,
        ITimberbornConfigurableFireSimParameters
    {
        public int Width { get; } = width;

        public int Height { get; } = height;

        public int Depth { get; } = depth;

        public List<FireSimChange> RegisteredChanges { get; } = [];

        public Queue<GpuFireStepResult> TickResults { get; } = [];

        public int TickCallCount { get; private set; }

        public bool FailNextTick { get; set; }

        public FireSimParameters Parameters { get; private set; } = FireSimParameters.Default;

        public void RegisterChange(FireSimChange change)
        {
            RegisteredChanges.Add(change);
        }

        public GpuFireStepResult Tick()
        {
            if (FailNextTick)
            {
                FailNextTick = false;
                throw new InvalidOperationException("Simulated dispatch failure.");
            }
            TickCallCount++;
            return TickResults.Count > 0
                ? TickResults.Dequeue()
                : new GpuFireStepResult([], Tick: (uint)TickCallCount);
        }

        public void UpdateParameters(FireSimParameters parameters)
        {
            Parameters = parameters;
        }

        public IDisposable Subscribe(IFireSimListener listener)
        {
            return NullDisposable.Instance;
        }
    }

    private sealed class NullDisposable : IDisposable
    {
        public static readonly NullDisposable Instance = new();

        private NullDisposable()
        {
        }

        public void Dispose()
        {
        }
    }
}
