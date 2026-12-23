using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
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
            logSink, TimberbornQaCommandAccess.Development,
            new QaCommandHandlers { Burnout = buildingBurnoutStimulus });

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
            logSink, TimberbornQaCommandAccess.Development,
            new QaCommandHandlers { Suppression = waterSuppressionStimulus });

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
            logSink, TimberbornQaCommandAccess.Development,
            new QaCommandHandlers { AshWater = ashWaterStimulus });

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
    [InlineData("qa-water-suppression-stimulus burnable", "burnable")]
    [InlineData("qa-water-suppression-stimulus tree", "tree")]
    [InlineData("qa-water-suppression-stimulus center-tree", "center-tree")]
    [InlineData("qa-water-suppression-stimulus selected-tree", "selected-tree")]
    [InlineData("qa-water-suppression-stimulus tainted-ash", "tainted-ash")]
    [InlineData("qa-water-suppression-stimulus vegetation", "vegetation")]
    [InlineData("qa-water-suppression-stimulus crop", "crop")]
    [InlineData("qa-water-suppression-stimulus bush", "bush")]
    [InlineData("qa-water-suppression-stimulus building", "building")]
    [InlineData("qa-water-suppression-stimulus lodge", "lodge")]
    [InlineData("qa-water-suppression-stimulus district-center", "district-center")]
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
            new RecordingLogSink(), TimberbornQaCommandAccess.Development,
            new QaCommandHandlers { Delta = deltaStimulus, Suppression = waterSuppressionStimulus });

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

    [Theory]
    [InlineData("dynamite")]
    [InlineData("detonator")]
    [InlineData("tunnel")]
    [InlineData("beaver-exposure")]
    [InlineData("TOXIC-BEAVER-EXPOSURE")]
    [InlineData("unknown")]
    [InlineData("infrastructure")]
    [InlineData("path-infrastructure")]
    [InlineData("water-infrastructure")]
    [InlineData("power-infrastructure")]
    public void WaterSuppressionRejectsSelectorsWithoutBurnableImportedCellsBeforeReadingTheWorld(string selector)
    {
        var state = new RecordingStateProvider(new(IsSimulatorIntegrated: true, WildfireEnabled: true));
        var water = new RecordingWaterSuppressionStimulus(
            new(selector, 91, 3, 4, 2, WildfireMaterialClass.Infrastructure, 77u, 498, 3, 1));
        var bridge = new TimberbornQaCommandBridge(state, new RecordingLogSink(),
            TimberbornQaCommandAccess.Development, new QaCommandHandlers { Suppression = water });

        var result = bridge.Execute($"qa-water-suppression-stimulus {selector}");

        Assert.False(result.Success);
        Assert.Contains("does not accept arguments", result.Message);
        Assert.Equal(0, water.CallCount);
        Assert.Equal(0, state.CallCount);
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
            logSink, TimberbornQaCommandAccess.Development,
            new QaCommandHandlers { Duration = burnDurationStimulus });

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
}
