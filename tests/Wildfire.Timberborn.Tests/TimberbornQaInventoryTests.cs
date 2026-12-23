using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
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
}
