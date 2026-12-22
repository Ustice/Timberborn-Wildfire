namespace Wildfire.Timberborn.Qa;

public sealed partial class TimberbornQaCommandBridge
{
    public const string StatusCommand = "status";
    public const string HelpCommand = "help";
    public const string QaReadinessCommand = "qa-readiness";
    public const string QaDeltaStimulusCommand = "qa-delta-stimulus";
    public const string QaBuildingBurnoutStimulusCommand = "qa-building-burnout-stimulus";
    public const string QaWaterSuppressionStimulusCommand = "qa-water-suppression-stimulus";
    public const string QaAshWaterStimulusCommand = "qa-ash-water-stimulus";
    public const string QaBurnDurationStimulusCommand = "qa-burn-duration-stimulus";
    public const string QaFirePresetCommand = "qa-fire-preset";
    public const string QaSoilMoistureRangeCommand = "qa-soil-moisture-range";
    public const string QaAshCellCommand = "qa-ash-cell";
    public const string QaAdjustInventoryCommand = "qa-adjust-inventory";
    public const string QaStoredMaterialStimulusCommand = "qa-stored-material-stimulus";

    private readonly ITimberbornQaCommandStateProvider _stateProvider;
    private readonly ITimberbornQaDeltaStimulus _deltaStimulus;
    private readonly ITimberbornQaBuildingBurnoutStimulus _buildingBurnoutStimulus;
    private readonly ITimberbornQaWaterSuppressionStimulus _waterSuppressionStimulus;
    private readonly ITimberbornQaAshWaterStimulus _ashWaterStimulus;
    private readonly ITimberbornQaBurnDurationStimulus _burnDurationStimulus;
    private readonly ITimberbornQaFireSimParameterPresetSelector _fireSimParameterPresetSelector;
    private readonly ITimberbornQaSoilMoistureMapProbe _soilMoistureMapProbe;
    private readonly ITimberbornQaAshCellProbe _ashCellProbe;
    private readonly ITimberbornQaInventoryAdjuster _inventoryAdjuster;
    private readonly ITimberbornQaStoredMaterialStimulus _storedMaterialStimulus;
    private readonly ITimberbornQaCommandLogSink _logSink;
    private readonly IReadOnlyDictionary<string, Func<TimberbornQaCommandResult>> _commands;

    public TimberbornQaCommandBridge()
        : this(
            TimberbornQaCommandStateProvider.Placeholder,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            NullTimberbornQaCommandLogSink.Instance)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            logSink,
            access: access)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(
            stateProvider,
            deltaStimulus,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            logSink,
            access: access)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(
            stateProvider,
            deltaStimulus,
            buildingBurnoutStimulus,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            logSink,
            access: access)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(
            stateProvider,
            deltaStimulus,
            buildingBurnoutStimulus,
            waterSuppressionStimulus,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            logSink,
            access: access)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaBurnDurationStimulus burnDurationStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(
            stateProvider,
            deltaStimulus,
            buildingBurnoutStimulus,
            waterSuppressionStimulus,
            burnDurationStimulus,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            logSink,
            access: access)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaBurnDurationStimulus burnDurationStimulus,
        ITimberbornQaFireSimParameterPresetSelector fireSimParameterPresetSelector,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(
            stateProvider,
            deltaStimulus,
            buildingBurnoutStimulus,
            waterSuppressionStimulus,
            burnDurationStimulus,
            fireSimParameterPresetSelector,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            logSink,
            access: access)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaSoilMoistureMapProbe soilMoistureMapProbe,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            soilMoistureMapProbe,
            logSink,
            access: access)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaAshCellProbe ashCellProbe,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance,
            logSink,
            ashCellProbe,
            access: access)
    {
    }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaBurnDurationStimulus burnDurationStimulus,
        ITimberbornQaFireSimParameterPresetSelector fireSimParameterPresetSelector,
        ITimberbornQaSoilMoistureMapProbe soilMoistureMapProbe,
        ITimberbornQaCommandLogSink logSink,
        ITimberbornQaAshCellProbe? ashCellProbe = null,
        ITimberbornQaAshWaterStimulus? ashWaterStimulus = null,
        ITimberbornQaInventoryAdjuster? inventoryAdjuster = null,
        ITimberbornQaStoredMaterialStimulus? storedMaterialStimulus = null,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics,
        ITimberbornQaBorrowedDuty? borrowedDuty = null,
        ITimberbornQaSession? session = null)
    {
        if (stateProvider is null)
        {
            throw new ArgumentNullException(nameof(stateProvider));
        }

        if (deltaStimulus is null)
        {
            throw new ArgumentNullException(nameof(deltaStimulus));
        }

        if (buildingBurnoutStimulus is null)
        {
            throw new ArgumentNullException(nameof(buildingBurnoutStimulus));
        }

        if (waterSuppressionStimulus is null)
        {
            throw new ArgumentNullException(nameof(waterSuppressionStimulus));
        }

        if (burnDurationStimulus is null)
        {
            throw new ArgumentNullException(nameof(burnDurationStimulus));
        }

        if (fireSimParameterPresetSelector is null)
        {
            throw new ArgumentNullException(nameof(fireSimParameterPresetSelector));
        }

        if (soilMoistureMapProbe is null)
        {
            throw new ArgumentNullException(nameof(soilMoistureMapProbe));
        }

        if (logSink is null)
        {
            throw new ArgumentNullException(nameof(logSink));
        }

        Access = access;
        _borrowedDuty = borrowedDuty;
        _session = session;
        _stateProvider = stateProvider;
        _deltaStimulus = deltaStimulus;
        _buildingBurnoutStimulus = buildingBurnoutStimulus;
        _waterSuppressionStimulus = waterSuppressionStimulus;
        _ashWaterStimulus = ashWaterStimulus ?? NullTimberbornQaAshWaterStimulus.Instance;
        _burnDurationStimulus = burnDurationStimulus;
        _fireSimParameterPresetSelector = fireSimParameterPresetSelector;
        _soilMoistureMapProbe = soilMoistureMapProbe;
        _ashCellProbe = ashCellProbe ?? NullTimberbornQaAshCellProbe.Instance;
        _inventoryAdjuster = inventoryAdjuster ?? NullTimberbornQaInventoryAdjuster.Instance;
        _storedMaterialStimulus = storedMaterialStimulus ?? NullTimberbornQaStoredMaterialStimulus.Instance;
        _logSink = logSink;
        Dictionary<string, Func<TimberbornQaCommandResult>> commands = new(StringComparer.OrdinalIgnoreCase)
        {
            [StatusCommand] = ExecuteStatus,
            [HelpCommand] = ExecuteHelp,
            [QaReadinessCommand] = ExecuteQaReadiness,
        };

        if (!ReferenceEquals(deltaStimulus, NullTimberbornQaDeltaStimulus.Instance))
        {
            commands[QaDeltaStimulusCommand] = () => ExecuteQaDeltaStimulus(null);
        }

        if (!ReferenceEquals(buildingBurnoutStimulus, NullTimberbornQaBuildingBurnoutStimulus.Instance))
        {
            commands[QaBuildingBurnoutStimulusCommand] = ExecuteQaBuildingBurnoutStimulus;
        }

        if (!ReferenceEquals(waterSuppressionStimulus, NullTimberbornQaWaterSuppressionStimulus.Instance))
        {
            commands[QaWaterSuppressionStimulusCommand] = () => ExecuteQaWaterSuppressionStimulus(null);
        }

        if (!ReferenceEquals(_ashWaterStimulus, NullTimberbornQaAshWaterStimulus.Instance))
        {
            commands[QaAshWaterStimulusCommand] = () => ExecuteQaAshWaterStimulus(null);
        }

        if (!ReferenceEquals(burnDurationStimulus, NullTimberbornQaBurnDurationStimulus.Instance))
        {
            commands[QaBurnDurationStimulusCommand] = () => ExecuteQaBurnDurationStimulus(null);
        }

        if (!ReferenceEquals(fireSimParameterPresetSelector, NullTimberbornQaFireSimParameterPresetSelector.Instance))
        {
            commands[QaFirePresetCommand] = () => ExecuteQaFirePreset(null);
        }

        if (!ReferenceEquals(soilMoistureMapProbe, NullTimberbornQaSoilMoistureMapProbe.Instance))
        {
            commands[QaSoilMoistureRangeCommand] = ExecuteQaSoilMoistureRange;
        }

        if (!ReferenceEquals(_ashCellProbe, NullTimberbornQaAshCellProbe.Instance))
        {
            commands[QaAshCellCommand] = () => ExecuteQaAshCell(null);
        }

        if (!ReferenceEquals(_inventoryAdjuster, NullTimberbornQaInventoryAdjuster.Instance))
        {
            commands[QaAdjustInventoryCommand] = () => ExecuteQaAdjustInventory(null);
        }

        if (!ReferenceEquals(_storedMaterialStimulus, NullTimberbornQaStoredMaterialStimulus.Instance))
        {
            commands[QaStoredMaterialStimulusCommand] = () => ExecuteQaStoredMaterialStimulus(null);
        }

        if (_borrowedDuty is not null)
            foreach (var command in TimberbornQaBorrowedDutyCommands.Names)
                commands[command] = () => ExecuteBorrowedDuty(command, command);
        if (_session is not null)
            foreach (var command in SessionCommands)
                commands[command] = () => ExecuteSession(command, command);
        _commands = commands;
    }

    public TimberbornQaCommandResult Execute(string? commandText)
    {
        if (commandText is null)
        {
            const string nullCommand = "null";
            _logSink.Info($"wildfire_command_request command={TimberbornLog.FormatToken(nullCommand)}");

            TimberbornQaCommandResult failure = TimberbornQaCommandResult.CreateFailure(
                nullCommand,
                "Command text is required.",
                TimberbornQaCommandState.Placeholder,
                KnownCommands);
            _logSink.Warning(failure.ResultToken);
            return failure;
        }

        string command = NormalizeCommand(commandText);
        _logSink.Info($"wildfire_command_request command={TimberbornLog.FormatToken(command)}");

        if (!_commands.TryGetValue(command, out Func<TimberbornQaCommandResult>? handler) &&
            !TimberbornQaBorrowedDutyCommands.Handles(command))
        {
            TimberbornQaCommandResult failure = TimberbornQaCommandResult.CreateFailure(
                command,
                $"Unknown command '{command}'.",
                TimberbornQaCommandState.Placeholder,
                KnownCommands);
            _logSink.Warning(failure.ResultToken);
            return failure;
        }

        if (!TimberbornQaCommandPolicy.CanExecute(Access, command))
        {
            TimberbornQaCommandResult failure = TimberbornQaCommandResult.CreateFailure(
                command,
                "qa_mutations_disabled",
                TimberbornQaCommandState.Placeholder,
                KnownCommands);
            _logSink.Warning(failure.ResultToken);
            return failure;
        }

        if (IsSimulatorChangeCommand(command) && !CanAcceptArguments(command, commandText) && HasArguments(commandText))
        {
            TimberbornQaCommandResult failure = TimberbornQaCommandResult.CreateFailure(
                command,
                $"Command '{command}' does not accept arguments.",
                TimberbornQaCommandState.Placeholder,
                KnownCommands);
            _logSink.Warning(failure.ResultToken);
            return failure;
        }

        if (IsSimulatorChangeCommand(command))
        {
            TimberbornQaCommandState state = _stateProvider.GetState();
            if (!state.WildfireEnabled)
            {
                TimberbornQaCommandResult failure = TimberbornQaCommandResult.CreateFailure(
                    command,
                    "wildfire_disabled",
                    state,
                    KnownCommands);
                _logSink.Warning(failure.ResultToken);
                return failure;
            }
        }

        try
        {
            TimberbornQaCommandResult result =
                SessionCommands.Contains(command, StringComparer.OrdinalIgnoreCase)
                    ? ExecuteSession(command.ToLowerInvariant(), commandText)
                    : TimberbornQaBorrowedDutyCommands.Handles(command)
                    ? ExecuteBorrowedDuty(command, commandText)
                    : StringComparer.OrdinalIgnoreCase.Equals(command, QaBurnDurationStimulusCommand)
                    ? ExecuteQaBurnDurationStimulus(commandText)
                    : StringComparer.OrdinalIgnoreCase.Equals(command, QaFirePresetCommand)
                        ? ExecuteQaFirePreset(commandText)
                        : StringComparer.OrdinalIgnoreCase.Equals(command, QaDeltaStimulusCommand)
                            ? ExecuteQaDeltaStimulus(commandText)
                            : StringComparer.OrdinalIgnoreCase.Equals(command, QaWaterSuppressionStimulusCommand)
                                ? ExecuteQaWaterSuppressionStimulus(commandText)
                                : StringComparer.OrdinalIgnoreCase.Equals(command, QaAshWaterStimulusCommand)
                                    ? ExecuteQaAshWaterStimulus(commandText)
                                    : StringComparer.OrdinalIgnoreCase.Equals(command, QaAshCellCommand)
                                        ? ExecuteQaAshCell(commandText)
                                        : StringComparer.OrdinalIgnoreCase.Equals(command, QaAdjustInventoryCommand)
                                            ? ExecuteQaAdjustInventory(commandText)
                                            : StringComparer.OrdinalIgnoreCase.Equals(command, QaStoredMaterialStimulusCommand)
                                                ? ExecuteQaStoredMaterialStimulus(commandText)
                                                : handler!();
            _logSink.Info(result.ResultToken);
            return result;
        }
        catch (Exception exception)
        {
            TimberbornQaCommandState state;
            try
            {
                state = _stateProvider.GetState();
            }
            catch
            {
                state = TimberbornQaCommandState.Placeholder;
            }

            TimberbornQaCommandResult failure = TimberbornQaCommandResult.CreateFailure(
                command,
                exception.Message,
                state,
                KnownCommands);
            _logSink.Warning(failure.ResultToken);
            return failure;
        }
    }

    public TimberbornQaCommandAccess Access { get; }

    public string AccessMode => TimberbornQaCommandPolicy.Mode(Access);

    public IReadOnlyList<string> KnownCommands => _commands.Keys
        .Where(command => TimberbornQaCommandPolicy.CanExecute(Access, command))
        .OrderBy(command => command, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private TimberbornQaCommandResult ExecuteStatus()
    {
        return TimberbornQaCommandResult.CreateSuccess(StatusCommand, _stateProvider.GetState(), KnownCommands);
    }

    private TimberbornQaCommandResult ExecuteHelp()
    {
        string writableCommands = string.Join(
            ",",
            KnownCommands.Where(IsSimulatorChangeCommand));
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

    private TimberbornQaCommandResult ExecuteQaSoilMoistureRange()
    {
        TimberbornQaSoilMoistureRangeResult range = _soilMoistureMapProbe.ScanSoilMoistureRange();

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

    private TimberbornQaCommandResult ExecuteQaAshCell(string? commandText)
    {
        int? cellIndex = ParseCellIndex(commandText);
        TimberbornQaCommandState state = _stateProvider.GetState();
        if (!cellIndex.HasValue)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAshCellCommand,
                "Command 'qa-ash-cell' requires one non-negative cell index.",
                state,
                KnownCommands);
        }

        TimberbornQaAshCellProbeResult cell = _ashCellProbe.InspectAshCell(cellIndex.Value);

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

    private TimberbornQaCommandResult ExecuteQaAdjustInventory(string? commandText)
    {
        string? profile = ParseInventoryAdjustmentProfile(commandText);
        if (profile is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAdjustInventoryCommand,
                $"Command 'qa-adjust-inventory' requires one profile: {string.Join(", ", TimberbornQaInventoryAdjustmentProfiles.All)}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaInventoryAdjustmentResult adjustmentResult =
            _inventoryAdjuster.AdjustInventory(profile);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaAdjustInventoryCommand,
            state,
            KnownCommands,
            "adjusted_inventory_" +
            $"profile={adjustmentResult.Profile}_" +
            $"targets_scanned={adjustmentResult.TargetsScanned}_" +
            $"targets_adjusted={adjustmentResult.TargetsAdjusted}_" +
            $"explosives_added={adjustmentResult.ExplosivesAdded}_" +
            $"badwater_added={adjustmentResult.BadwaterAdded}_" +
            $"fertile_ash_added={adjustmentResult.FertileAshAdded}_" +
            $"logs_added={adjustmentResult.LogsAdded}");
    }

    private TimberbornQaCommandResult ExecuteQaDeltaStimulus(string? commandText)
    {
        string targetSelector = ParseFieldTargetSelector(commandText) ?? TimberbornQaFieldTargetSelectors.Default;
        TimberbornQaDeltaStimulusResult stimulusResult = _deltaStimulus.QueueDeltaStimulus(targetSelector);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaDeltaStimulusCommand,
            state,
            KnownCommands,
            "queued_imported_field_stimulus_" +
            $"target_selector={stimulusResult.TargetSelector}_" +
            $"target_material={stimulusResult.MaterialClass}_" +
            $"companion_target_id={stimulusResult.CompanionTargetId}_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"initial_cell={stimulusResult.InitialCell}_" +
            $"set_heat={stimulusResult.SetHeat}_" +
            $"set_ash={FormatNumber(stimulusResult.SetAsh)}_" +
            $"set_ash_contamination={FormatNumber(stimulusResult.SetAshContamination)}_" +
            $"queued_heat_changes={stimulusResult.QueuedHeatChangeCount}_" +
            $"queued_ash_changes={FormatNumber(stimulusResult.QueuedAshChangeCount)}_" +
            $"set_smoke={FormatNumber(stimulusResult.SetSmoke)}_" +
            $"set_smoke_contamination={FormatNumber(stimulusResult.SetSmokeContamination)}_" +
            $"queued_smoke_changes={FormatNumber(stimulusResult.QueuedSmokeChangeCount)}_" +
            $"burn_damage_target_key={TimberbornLog.FormatToken(stimulusResult.BurnDamageTargetKey)}_" +
            $"burn_damage_spec_id={TimberbornLog.FormatToken(stimulusResult.BurnDamageSpecId)}_" +
            $"burn_damage_target_kind={TimberbornLog.FormatToken(stimulusResult.BurnDamageTargetKind?.ToString())}_" +
            $"burn_damage_remaining_capacity={FormatNumber(stimulusResult.BurnDamageRemainingCapacity)}_" +
            $"burn_damage_probe_fuel={FormatNumber(stimulusResult.BurnDamageProbeFuel)}_" +
            $"burn_damage_spend_fuel={FormatNumber(stimulusResult.BurnDamageSpendFuel)}_" +
            $"direct_target_kind={TimberbornLog.FormatToken(stimulusResult.DirectTargetKind)}_" +
            $"direct_target_stable_id={TimberbornLog.FormatToken(stimulusResult.DirectTargetStableId)}_" +
            $"direct_target_scanned_cells={FormatNumber(stimulusResult.DirectTargetScannedCellCount)}_" +
            $"target_source={TimberbornLog.FormatToken(stimulusResult.TargetSource)}_" +
            $"registered_burn_damage_targets={FormatNumber(stimulusResult.RegisteredBurnDamageTargetCount)}_" +
            $"registered_crop_burn_targets={FormatNumber(stimulusResult.RegisteredCropBurnTargetCount)}_" +
            $"registered_crop_burn_owned_cells={FormatNumber(stimulusResult.RegisteredCropBurnOwnedCellCount)}_" +
            $"sustained_heat_set_cell={FormatNumber(stimulusResult.SustainedHeatSetCell)}_" +
            $"sustained_heat_requested_cycles={FormatNumber(stimulusResult.SustainedHeatRequestedCycleCount)}_" +
            $"sustained_heat_completed_cycles={FormatNumber(stimulusResult.SustainedHeatCompletedCycleCount)}_" +
            $"sustained_heat_remaining_cycles={FormatNumber(stimulusResult.SustainedHeatRemainingCycleCount)}_" +
            $"sustained_heat_queued_cycle={FormatNumber(stimulusResult.SustainedHeatQueuedCycleNumber)}_" +
            $"beaver_exposure_target_beaver_id={TimberbornLog.FormatToken(stimulusResult.BeaverExposureTargetBeaverId)}_" +
            $"beaver_exposure_target_beaver_x={FormatNumber(stimulusResult.BeaverExposureTargetBeaverX)}_" +
            $"beaver_exposure_target_beaver_y={FormatNumber(stimulusResult.BeaverExposureTargetBeaverY)}_" +
            $"beaver_exposure_target_beaver_z={FormatNumber(stimulusResult.BeaverExposureTargetBeaverZ)}_" +
            $"beaver_exposure_target_candidate_cells={FormatNumber(stimulusResult.BeaverExposureTargetCandidateCells)}_" +
            $"beaver_exposure_target_sampled_beavers={FormatNumber(stimulusResult.BeaverExposureTargetSampledBeavers)}_" +
            $"beaver_exposure_target_skipped_no_position_api={FormatNumber(stimulusResult.BeaverExposureTargetSkippedNoPositionApi)}_" +
            $"beaver_exposure_target_skipped_bounded_sampling={FormatNumber(stimulusResult.BeaverExposureTargetSkippedBoundedSampling)}");
    }

    private TimberbornQaCommandResult ExecuteQaStoredMaterialStimulus(string? commandText)
    {
        string? target = ParseStoredMaterialStimulusTarget(commandText);
        if (target is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaStoredMaterialStimulusCommand,
                $"Command 'qa-stored-material-stimulus' requires one target: {string.Join(", ", TimberbornQaStoredMaterialStimulusTargets.All)}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaStoredMaterialStimulusResult stimulusResult =
            _storedMaterialStimulus.QueueStoredMaterialStimulus(target);
        TimberbornQaCommandState state = _stateProvider.GetState();
        TimberbornQaStoredMaterialStimulusQueuedTarget? primaryTarget = stimulusResult.Targets.FirstOrDefault();

        return TimberbornQaCommandResult.CreateSuccess(
            QaStoredMaterialStimulusCommand,
            state,
            KnownCommands,
            "queued_stored_material_stimulus_" +
            $"target={stimulusResult.Target}_" +
            $"target_count={stimulusResult.Targets.Count}_" +
            $"target_key={TimberbornLog.FormatToken(primaryTarget?.TargetKey)}_" +
            $"target_spec_id={TimberbornLog.FormatToken(primaryTarget?.TargetSpecId)}_" +
            $"target_good_id={TimberbornLog.FormatToken(primaryTarget?.GoodId)}_" +
            $"target_stock_before={FormatNumber(primaryTarget?.StockBefore)}_" +
            $"target_index={FormatNumber(primaryTarget?.CellIndex)}_" +
            $"target_x={FormatNumber(primaryTarget?.X)}_" +
            $"target_y={FormatNumber(primaryTarget?.Y)}_" +
            $"target_z={FormatNumber(primaryTarget?.Z)}_" +
            $"target_keys={TimberbornLog.FormatToken(string.Join("|", stimulusResult.Targets.Select(static item => item.TargetKey).Distinct(StringComparer.Ordinal)))}_" +
            $"target_good_ids={TimberbornLog.FormatToken(string.Join("|", stimulusResult.Targets.Select(static item => item.GoodId).Distinct(StringComparer.Ordinal)))}_" +
            $"set_heat={stimulusResult.SetHeat}_" +
            $"queued_heat_changes={stimulusResult.QueuedHeatChangeCount}");
    }

    private TimberbornQaCommandResult ExecuteQaBuildingBurnoutStimulus()
    {
        TimberbornQaBuildingBurnoutStimulusResult stimulusResult =
            _buildingBurnoutStimulus.QueueBuildingBurnoutStimulus();
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaBuildingBurnoutStimulusCommand,
            state,
            KnownCommands,
            "queued_building_burnout_stimulus_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"scanned_cells={stimulusResult.ScannedCellCount}_" +
            $"set_heat={stimulusResult.SetHeat}_" +
            $"set_fuel={stimulusResult.SetFuel}_" +
            $"queued_field_changes={stimulusResult.QueuedFieldChangeCount}");
    }

    private TimberbornQaCommandResult ExecuteQaWaterSuppressionStimulus(string? commandText)
    {
        string targetSelector = ParseFieldTargetSelector(commandText) ?? TimberbornQaFieldTargetSelectors.Default;
        TimberbornQaWaterSuppressionStimulusResult stimulusResult =
            _waterSuppressionStimulus.QueueWaterSuppressionStimulus(targetSelector);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaWaterSuppressionStimulusCommand,
            state,
            KnownCommands,
            "queued_water_suppression_stimulus_" +
            $"target_selector={stimulusResult.TargetSelector}_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"target_material={stimulusResult.MaterialClass}_" +
            $"companion_target_id={stimulusResult.CompanionTargetId}_" +
            $"target_soil_contamination={stimulusResult.TargetSoilContamination}_" +
            $"affected_cell_contaminated={stimulusResult.IsAffectedCellContaminated.ToString().ToLowerInvariant()}_" +
            $"contaminated_suppression_input={stimulusResult.IsContaminatedSuppressionInput.ToString().ToLowerInvariant()}_" +
            $"badwater_suppression_input={stimulusResult.IsBadwaterSuppressionInput.ToString().ToLowerInvariant()}_" +
            $"initial_cell={stimulusResult.InitialCell}_" +
            $"set_water={stimulusResult.SetWater}_" +
            $"queued_water_changes={stimulusResult.QueuedWaterChangeCount}");
    }

    private TimberbornQaCommandResult ExecuteQaAshWaterStimulus(string? commandText)
    {
        string? target = ParseAshWaterStimulusTarget(commandText);
        if (target is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAshWaterStimulusCommand,
                "Command 'qa-ash-water-stimulus' requires one target: clean or tainted.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaAshWaterStimulusResult stimulusResult =
            _ashWaterStimulus.QueueAshWaterStimulus(target);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaAshWaterStimulusCommand,
            state,
            KnownCommands,
            "queued_ash_water_stimulus_" +
            $"target={stimulusResult.Target}_" +
            $"ash_quality={stimulusResult.AshQuality}_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"target_material={stimulusResult.MaterialClass}_" +
            $"companion_target_id={stimulusResult.CompanionTargetId}_" +
            $"initial_cell={stimulusResult.InitialCell}_" +
            $"set_ash={stimulusResult.SetAsh}_" +
            $"set_ash_contamination={stimulusResult.SetAshContamination}_" +
            $"set_water={stimulusResult.SetWater}_" +
            $"queued_ash_changes={stimulusResult.QueuedAshChangeCount}_" +
            $"queued_water_changes={stimulusResult.QueuedWaterChangeCount}_" +
            $"expected_water_taint_attempts={stimulusResult.ExpectedWaterTaintAttemptCount}_" +
            $"expected_water_taint={stimulusResult.ExpectedWaterTaint.ToString().ToLowerInvariant()}");
    }

    private TimberbornQaCommandResult ExecuteQaBurnDurationStimulus(string? commandText)
    {
        string? target = ParseBurnDurationTarget(commandText);
        if (target is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaBurnDurationStimulusCommand,
                "Command 'qa-burn-duration-stimulus' requires one target: low, medium, or high.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaBurnDurationStimulusResult stimulusResult =
            _burnDurationStimulus.QueueBurnDurationStimulus(target);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaBurnDurationStimulusCommand,
            state,
            KnownCommands,
            "queued_burn_duration_stimulus_" +
            $"target={stimulusResult.Target}_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"target_material={stimulusResult.MaterialClass}_" +
            $"companion_target_id={stimulusResult.CompanionTargetId}_" +
            $"initial_cell={stimulusResult.InitialCell}_" +
            $"initial_fuel={stimulusResult.InitialFuel}_" +
            $"set_heat={stimulusResult.SetHeat}_" +
            $"timeout_ticks={stimulusResult.TimeoutTicks}_" +
            $"sustained_heat_ticks={stimulusResult.SustainedHeatTicks}_" +
            $"queued_heat_changes={stimulusResult.QueuedHeatChangeCount}");
    }

    private TimberbornQaCommandResult ExecuteQaFirePreset(string? commandText)
    {
        string? presetName = ParseFirePresetName(commandText);
        if (presetName is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaFirePresetCommand,
                $"Command 'qa-fire-preset' requires one preset: {string.Join(", ", TimberbornFireSimParameterPresets.All.Select(static preset => preset.Name))}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaFireSimParameterPresetResult presetResult =
            _fireSimParameterPresetSelector.SelectFireSimParameterPreset(presetName);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaFirePresetCommand,
            state,
            KnownCommands,
            "selected_fire_sim_preset_" +
            $"name={presetResult.Name}_" +
            $"ignition={presetResult.Parameters.IgnitionPoint}_" +
            $"water_ignition_penalty={presetResult.Parameters.FireWaterIgnitionPenalty}");
    }

    private static string NormalizeCommand(string commandText)
    {
        string command = commandText.Trim();

        if (string.IsNullOrEmpty(command))
        {
            return StatusCommand;
        }

        return command.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
    }

    private static bool HasArguments(string commandText)
    {
        return commandText.Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .Any();
    }

    private static bool CanAcceptArguments(string command, string commandText)
    {
        string? fieldTargetSelector = ParseFieldTargetSelector(commandText);
        return StringComparer.OrdinalIgnoreCase.Equals(command, QaDeltaStimulusCommand) &&
            fieldTargetSelector is not null ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaWaterSuppressionStimulusCommand) &&
            fieldTargetSelector is not null &&
            fieldTargetSelector != TimberbornQaFieldTargetSelectors.BeaverExposure &&
            !TimberbornQaFieldTargetSelectors.IsDirectConsequenceTargetSelector(fieldTargetSelector) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaAshWaterStimulusCommand) &&
            ParseAshWaterStimulusTarget(commandText) is not null ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaBurnDurationStimulusCommand) &&
            ParseBurnDurationTarget(commandText) is not null ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaFirePresetCommand) &&
            ParseFirePresetName(commandText) is not null ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaAdjustInventoryCommand) &&
            HasSingleArgument(commandText) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaStoredMaterialStimulusCommand) &&
            HasSingleArgument(commandText);
    }

    private static bool HasSingleArgument(string commandText)
    {
        return commandText.Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Length == 2;
    }

    private static string? ParseFieldTargetSelector(string? commandText)
    {
        string[] tokens = (commandText ?? string.Empty)
            .Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length == 1)
        {
            return TimberbornQaFieldTargetSelectors.Default;
        }

        if (tokens.Length != 2)
        {
            return null;
        }

        string selector = tokens[1].Trim().ToLowerInvariant();
        return TimberbornQaFieldTargetSelectors.IsKnown(selector) ? selector : null;
    }

    private static string? ParseBurnDurationTarget(string? commandText)
    {
        string[] tokens = (commandText ?? string.Empty)
            .Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length != 2)
        {
            return null;
        }

        string target = tokens[1].Trim().ToLowerInvariant();
        return TimberbornQaBurnDurationStimulusTargets.IsKnownTarget(target) ? target : null;
    }

    private static string? ParseAshWaterStimulusTarget(string? commandText)
    {
        string[] tokens = (commandText ?? string.Empty)
            .Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length != 2)
        {
            return null;
        }

        string target = tokens[1].Trim().ToLowerInvariant();
        return TimberbornQaAshWaterStimulusTargets.IsKnownTarget(target) ? target : null;
    }

    private static string? ParseFirePresetName(string? commandText)
    {
        string[] tokens = (commandText ?? string.Empty)
            .Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length != 2)
        {
            return null;
        }

        string presetName = tokens[1].Trim().ToLowerInvariant();
        return TimberbornFireSimParameterPresets.TryGet(presetName, out _)
            ? presetName
            : null;
    }

    private static string? ParseInventoryAdjustmentProfile(string? commandText)
    {
        string[] tokens = (commandText ?? string.Empty)
            .Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length != 2)
        {
            return null;
        }

        string profile = tokens[1].Trim().ToLowerInvariant();
        return TimberbornQaInventoryAdjustmentProfiles.IsKnown(profile) ? profile : null;
    }

    private static string? ParseStoredMaterialStimulusTarget(string? commandText)
    {
        string[] tokens = (commandText ?? string.Empty)
            .Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length != 2)
        {
            return null;
        }

        string target = tokens[1].Trim().ToLowerInvariant();
        return TimberbornQaStoredMaterialStimulusTargets.IsKnown(target) ? target : null;
    }

    private static int? ParseCellIndex(string? commandText)
    {
        string[] tokens = (commandText ?? string.Empty)
            .Trim()
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        if (tokens.Length != 2)
        {
            return null;
        }

        return int.TryParse(tokens[1], out int cellIndex) && cellIndex >= 0
            ? cellIndex
            : null;
    }

    private static bool IsSimulatorChangeCommand(string command)
    {
        return StringComparer.OrdinalIgnoreCase.Equals(command, QaDeltaStimulusCommand) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaBuildingBurnoutStimulusCommand) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaWaterSuppressionStimulusCommand) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaAshWaterStimulusCommand) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaBurnDurationStimulusCommand) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaFirePresetCommand) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaAdjustInventoryCommand) ||
            StringComparer.OrdinalIgnoreCase.Equals(command, QaStoredMaterialStimulusCommand);
    }

    private static string FormatFloat(float? value)
    {
        return value?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatNumber(int? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatNumber(byte? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatNumber(uint? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }
}
