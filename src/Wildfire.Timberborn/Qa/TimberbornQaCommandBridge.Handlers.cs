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
}
