using static Wildfire.Timberborn.Qa.QaFieldText;

namespace Wildfire.Timberborn.Qa;

public sealed partial class TimberbornQaCommandBridge
{
    private TimberbornQaCommandResult ExecuteStatus()
    {
        return TimberbornQaCommandResult.CreateSuccess(StatusCommand, _stateProvider.GetState(), KnownCommands);
    }

    private TimberbornQaCommandResult ExecuteHelp()
    {
        string writableCommands = string.Join(
            ",",
            KnownCommands.Where(name => _commands[name] is { ChangesSimulator: true }));
        string message = string.IsNullOrEmpty(writableCommands)
            ? $"Supported commands are read-only: {string.Join(", ", KnownCommands)}."
            : "Supported commands: " +
            $"{string.Join(",", KnownCommands)}. " +
            $"QA-only simulator change commands: {writableCommands}.";

        return TimberbornQaCommandResult.CreateSuccess(
            HelpCommand,
            _stateProvider.GetState(),
            KnownCommands,
            $"command_access={AccessMode}. {message}");
    }

    private TimberbornQaCommandResult ExecuteQaReadiness()
    {
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaReadinessCommand,
            state,
            KnownCommands,
            state.WildfireEnabled
                ? state.IsLoadedGameReady ? "loaded_game_ready" : "loaded_game_not_ready"
                : "wildfire_disabled");
    }

    private TimberbornQaCommandResult ExecuteQaSoilMoistureRange(
        ITimberbornQaSoilMoistureMapProbe soilMoistureMapProbe)
    {
        TimberbornQaSoilMoistureRangeResult range = soilMoistureMapProbe.ScanSoilMoistureRange();

        return TimberbornQaCommandResult.CreateSuccess(
            QaSoilMoistureRangeCommand,
            _stateProvider.GetState(),
            KnownCommands,
            "soil_moisture_range_" +
            $"samples={range.SampleCount}_" +
            $"skipped={range.SkippedCount}_" +
            $"moist_cells={range.MoistCellCount}_" +
            $"min={FormatFloat(range.Min)}_" +
            $"max={FormatFloat(range.Max)}_" +
            $"avg={FormatFloat(range.Average)}_" +
            $"min_x={range.MinX}_min_y={range.MinY}_min_z={range.MinZ}_" +
            $"max_x={range.MaxX}_max_y={range.MaxY}_max_z={range.MaxZ}");
    }

    private TimberbornQaCommandResult ExecuteQaAshCell(ITimberbornQaAshCellProbe ashCellProbe, string? argument)
    {
        TimberbornQaCommandState state = _stateProvider.GetState();
        if (!int.TryParse(argument, out int cellIndex) || cellIndex < 0)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAshCellCommand,
                "Command 'qa-ash-cell' requires one non-negative cell index.",
                state,
                KnownCommands);
        }

        TimberbornQaAshCellProbeResult cell = ashCellProbe.InspectAshCell(cellIndex);

        return TimberbornQaCommandResult.CreateSuccess(
            QaAshCellCommand,
            state,
            KnownCommands,
            "ash_cell_" +
            $"cell_index={cell.CellIndex}_" +
            $"valid={cell.IsValid.ToString().ToLowerInvariant()}_" +
            $"x={FormatNumber(cell.X)}_" +
            $"y={FormatNumber(cell.Y)}_" +
            $"z={FormatNumber(cell.Z)}_" +
            $"packed_transport={FormatNumber(cell.PackedTransport)}_" +
            $"steam={FormatNumber(cell.Steam)}_" +
            $"smoke={FormatNumber(cell.Smoke)}_" +
            $"smoke_contamination={FormatNumber(cell.SmokeContamination)}_" +
            $"ash={FormatNumber(cell.Ash)}_" +
            $"ash_contamination={FormatNumber(cell.AshContamination)}_" +
            $"source={cell.Source.ToString().ToLowerInvariant()}_" +
            $"read_model_present={cell.ReadModelPresent.ToString().ToLowerInvariant()}_" +
            $"read_model_strength={FormatNumber(cell.ReadModelStrength)}_" +
            $"read_model_quality={TimberbornLog.FormatToken(cell.ReadModelQuality)}");
    }

    private TimberbornQaCommandResult ExecuteQaAdjustInventory(
        ITimberbornQaInventoryAdjuster inventoryAdjuster, string? profile)
    {
        if (profile is null || !TimberbornQaInventoryAdjustmentProfiles.IsKnown(profile))
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAdjustInventoryCommand,
                $"Command 'qa-adjust-inventory' requires one profile: {string.Join(", ", TimberbornQaInventoryAdjustmentProfiles.All)}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        var result = inventoryAdjuster.AdjustInventory(profile);
        return TimberbornQaCommandResult.CreateSuccess(
            QaAdjustInventoryCommand, _stateProvider.GetState(), KnownCommands, QaStimulusText.Reply(result));
    }

    private TimberbornQaCommandResult ExecuteQaDeltaStimulus(
        ITimberbornQaDeltaStimulus deltaStimulus, string? selector)
    {
        string targetSelector = selector ?? TimberbornQaFieldTargetSelectors.Default;
        var result = deltaStimulus.QueueDeltaStimulus(targetSelector);
        return TimberbornQaCommandResult.CreateSuccess(
            QaDeltaStimulusCommand, _stateProvider.GetState(), KnownCommands, QaStimulusText.Reply(result));
    }

    private TimberbornQaCommandResult ExecuteQaStoredMaterialStimulus(
        ITimberbornQaStoredMaterialStimulus storedMaterialStimulus, string? target)
    {
        if (target is null || !TimberbornQaStoredMaterialStimulusTargets.IsKnown(target))
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaStoredMaterialStimulusCommand,
                $"Command 'qa-stored-material-stimulus' requires one target: {string.Join(", ", TimberbornQaStoredMaterialStimulusTargets.All)}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        var result = storedMaterialStimulus.QueueStoredMaterialStimulus(target);
        return TimberbornQaCommandResult.CreateSuccess(
            QaStoredMaterialStimulusCommand, _stateProvider.GetState(), KnownCommands, QaStimulusText.Reply(result));
    }

    private TimberbornQaCommandResult ExecuteQaBuildingBurnoutStimulus(
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus)
    {
        var result = buildingBurnoutStimulus.QueueBuildingBurnoutStimulus();
        return TimberbornQaCommandResult.CreateSuccess(
            QaBuildingBurnoutStimulusCommand, _stateProvider.GetState(), KnownCommands, QaStimulusText.Reply(result));
    }

    private TimberbornQaCommandResult ExecuteQaWaterSuppressionStimulus(
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus, string? selector)
    {
        string targetSelector = selector ?? TimberbornQaFieldTargetSelectors.Default;
        var result = waterSuppressionStimulus.QueueWaterSuppressionStimulus(targetSelector);
        return TimberbornQaCommandResult.CreateSuccess(
            QaWaterSuppressionStimulusCommand, _stateProvider.GetState(), KnownCommands, QaStimulusText.Reply(result));
    }

    private TimberbornQaCommandResult ExecuteQaAshWaterStimulus(
        ITimberbornQaAshWaterStimulus ashWaterStimulus, string? target)
    {
        if (target is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAshWaterStimulusCommand,
                "Command 'qa-ash-water-stimulus' requires one target: clean or tainted.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        var result = ashWaterStimulus.QueueAshWaterStimulus(target);
        return TimberbornQaCommandResult.CreateSuccess(
            QaAshWaterStimulusCommand, _stateProvider.GetState(), KnownCommands, QaStimulusText.Reply(result));
    }

    private TimberbornQaCommandResult ExecuteQaBurnDurationStimulus(
        ITimberbornQaBurnDurationStimulus burnDurationStimulus, string? target)
    {
        if (target is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaBurnDurationStimulusCommand,
                "Command 'qa-burn-duration-stimulus' requires one target: low, medium, or high.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        var result = burnDurationStimulus.QueueBurnDurationStimulus(target);
        return TimberbornQaCommandResult.CreateSuccess(
            QaBurnDurationStimulusCommand, _stateProvider.GetState(), KnownCommands, QaStimulusText.Reply(result));
    }

    private TimberbornQaCommandResult ExecuteQaFirePreset(
        ITimberbornQaFireSimParameterPresetSelector fireSimParameterPresetSelector, string? presetName)
    {
        if (presetName is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaFirePresetCommand,
                $"Command 'qa-fire-preset' requires one preset: {string.Join(", ", TimberbornFireSimParameterPresets.All.Select(static preset => preset.Name))}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        var result = fireSimParameterPresetSelector.SelectFireSimParameterPreset(presetName);
        return TimberbornQaCommandResult.CreateSuccess(
            QaFirePresetCommand, _stateProvider.GetState(), KnownCommands, QaStimulusText.Reply(result));
    }
}
