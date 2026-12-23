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
    private readonly ITimberbornQaCommandLogSink _logSink;
    private readonly Dictionary<string, Route> _commands = new(StringComparer.OrdinalIgnoreCase);

    public TimberbornQaCommandAccess Access { get; }
    public string AccessMode => TimberbornQaCommandPolicy.Mode(Access);
    public IReadOnlyList<string> KnownCommands { get; }

    public TimberbornQaCommandBridge()
        : this(TimberbornQaCommandStateProvider.Placeholder, NullTimberbornQaCommandLogSink.Instance) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, NullTimberbornQaDeltaStimulus.Instance, logSink, access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, NullTimberbornQaBuildingBurnoutStimulus.Instance, logSink,
            access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, buildingBurnoutStimulus,
            NullTimberbornQaWaterSuppressionStimulus.Instance, logSink, access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, buildingBurnoutStimulus, waterSuppressionStimulus,
            NullTimberbornQaBurnDurationStimulus.Instance, logSink, access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaBurnDurationStimulus burnDurationStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, buildingBurnoutStimulus, waterSuppressionStimulus,
            burnDurationStimulus, NullTimberbornQaFireSimParameterPresetSelector.Instance, logSink,
            access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaBurnDurationStimulus burnDurationStimulus,
        ITimberbornQaFireSimParameterPresetSelector fireSimParameterPresetSelector,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, buildingBurnoutStimulus, waterSuppressionStimulus,
            burnDurationStimulus, fireSimParameterPresetSelector,
            NullTimberbornQaSoilMoistureMapProbe.Instance, logSink, access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaSoilMoistureMapProbe soilMoistureMapProbe,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance, NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance, soilMoistureMapProbe, logSink,
            access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaAshCellProbe ashCellProbe,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance, NullTimberbornQaBurnDurationStimulus.Instance,
            NullTimberbornQaFireSimParameterPresetSelector.Instance,
            NullTimberbornQaSoilMoistureMapProbe.Instance, logSink, ashCellProbe, access: access) { }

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
        _stateProvider = stateProvider ?? throw new ArgumentNullException(nameof(stateProvider));
        if (deltaStimulus is null) throw new ArgumentNullException(nameof(deltaStimulus));
        if (buildingBurnoutStimulus is null) throw new ArgumentNullException(nameof(buildingBurnoutStimulus));
        if (waterSuppressionStimulus is null) throw new ArgumentNullException(nameof(waterSuppressionStimulus));
        if (burnDurationStimulus is null) throw new ArgumentNullException(nameof(burnDurationStimulus));
        if (fireSimParameterPresetSelector is null) throw new ArgumentNullException(nameof(fireSimParameterPresetSelector));
        if (soilMoistureMapProbe is null) throw new ArgumentNullException(nameof(soilMoistureMapProbe));
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        Access = access;

        Register(StatusCommand, _ => ExecuteStatus());
        Register(HelpCommand, _ => ExecuteHelp());
        Register(QaReadinessCommand, _ => ExecuteQaReadiness());
        if (soilMoistureMapProbe != NullTimberbornQaSoilMoistureMapProbe.Instance)
            Register(QaSoilMoistureRangeCommand, _ => ExecuteQaSoilMoistureRange(soilMoistureMapProbe));
        if (ashCellProbe is not null && ashCellProbe != NullTimberbornQaAshCellProbe.Instance)
            Register(QaAshCellCommand, request => ExecuteQaAshCell(ashCellProbe, request.Argument));

        if (deltaStimulus != NullTimberbornQaDeltaStimulus.Instance)
            RegisterChange(QaDeltaStimulusCommand, arg => ExecuteQaDeltaStimulus(deltaStimulus, arg),
                TimberbornQaFieldTargetSelectors.IsKnown);
        if (buildingBurnoutStimulus != NullTimberbornQaBuildingBurnoutStimulus.Instance)
            RegisterChange(QaBuildingBurnoutStimulusCommand, _ => ExecuteQaBuildingBurnoutStimulus(buildingBurnoutStimulus));
        if (waterSuppressionStimulus != NullTimberbornQaWaterSuppressionStimulus.Instance)
            RegisterChange(QaWaterSuppressionStimulusCommand, arg => ExecuteQaWaterSuppressionStimulus(waterSuppressionStimulus, arg),
                IsWaterTarget);
        if (ashWaterStimulus is not null && ashWaterStimulus != NullTimberbornQaAshWaterStimulus.Instance)
            RegisterChange(QaAshWaterStimulusCommand, arg => ExecuteQaAshWaterStimulus(ashWaterStimulus, arg),
                TimberbornQaAshWaterStimulusTargets.IsKnownTarget);
        if (burnDurationStimulus != NullTimberbornQaBurnDurationStimulus.Instance)
            RegisterChange(QaBurnDurationStimulusCommand, arg => ExecuteQaBurnDurationStimulus(burnDurationStimulus, arg),
                TimberbornQaBurnDurationStimulusTargets.IsKnownTarget);
        if (fireSimParameterPresetSelector != NullTimberbornQaFireSimParameterPresetSelector.Instance)
            RegisterChange(QaFirePresetCommand, arg => ExecuteQaFirePreset(fireSimParameterPresetSelector, arg),
                name => TimberbornFireSimParameterPresets.TryGet(name, out _));

        // These two handlers supply their own help for an unknown name.
        if (inventoryAdjuster is not null && inventoryAdjuster != NullTimberbornQaInventoryAdjuster.Instance)
            RegisterChange(QaAdjustInventoryCommand, arg => ExecuteQaAdjustInventory(inventoryAdjuster, arg), _ => true);
        if (storedMaterialStimulus is not null && storedMaterialStimulus != NullTimberbornQaStoredMaterialStimulus.Instance)
            RegisterChange(QaStoredMaterialStimulusCommand, arg => ExecuteQaStoredMaterialStimulus(storedMaterialStimulus, arg), _ => true);

        if (session is not null)
            foreach (var name in SessionCommands)
                Register(name, request => ExecuteSession(session, name, request.Text));

        // An unavailable brigade still has an explicit unsupported response,
        // but its commands must not appear in help.
        foreach (var name in TimberbornQaBorrowedDutyCommands.Names)
            Register(name, request => ExecuteBorrowedDuty(borrowedDuty, request.Name, request.Text),
                advertised: borrowedDuty is not null);

        KnownCommands = Array.AsReadOnly(_commands
            .Where(pair => pair.Value.Advertised && TimberbornQaCommandPolicy.CanExecute(access, pair.Key))
            .Select(pair => pair.Key)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    private static bool IsWaterTarget(string selector) =>
        TimberbornQaFieldTargetSelectors.IsKnown(selector) &&
        selector != TimberbornQaFieldTargetSelectors.BeaverExposure &&
        !TimberbornQaFieldTargetSelectors.IsDirectConsequenceTargetSelector(selector);

    private readonly record struct Request(string Name, string Text, bool HasArguments, string? Argument)
    {
        internal static Request Parse(string text)
        {
            // The bridge splits on spaces. Session and brigade grammars still
            // need the original text, including case and multiple arguments.
            var words = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var name = words.Length == 0 ? StatusCommand : words[0].Trim();
            return new(name, text, words.Length > 1, words.Length == 2 ? words[1] : null);
        }
    }

    private readonly record struct Route(Func<Request, TimberbornQaCommandResult> Run,
        bool Advertised, bool ChangesSimulator, Func<string, bool>? AcceptsArgument)
    {
        // Only simulator commands share this grammar. Omitted arguments
        // reach the handler for a default target or command-specific help.
        internal bool Accepts(Request request) =>
            !request.HasArguments || (request.Argument is { } arg && AcceptsArgument?.Invoke(arg) == true);
    }

    private void Register(string name, Func<Request, TimberbornQaCommandResult> run, bool advertised = true) =>
        _commands.Add(name, new Route(run, advertised, ChangesSimulator: false, null));

    private void RegisterChange(string name, Func<string?, TimberbornQaCommandResult> run,
        Func<string, bool>? acceptsArgument = null) =>
        _commands.Add(name, new Route(request => run(request.Argument),
            Advertised: true, ChangesSimulator: true, acceptsArgument));

    public TimberbornQaCommandResult Execute(string? commandText)
    {
        var reply = Dispatch(commandText);
        reply.FormatAndLog();
        return reply.Result;
    }

    internal QaCommandDispatch Dispatch(string? commandText)
    {
        var request = Request.Parse(commandText ?? "null");
        string command = request.Name;
        _logSink.Info($"wildfire_command_request command={TimberbornLog.FormatToken(command)}");

        if (commandText is null) return Reject(command, "Command text is required.");
        if (!_commands.TryGetValue(command, out var route)) return Reject(command, $"Unknown command '{command}'.");
        if (!TimberbornQaCommandPolicy.CanExecute(Access, command)) return Reject(command, "qa_mutations_disabled");

        // Session and brigade commands pass the same access check and
        // enforce their own argument and readiness rules.
        if (route.ChangesSimulator)
        {
            request = request with { Argument = request.Argument?.Trim().ToLowerInvariant() };
            if (!route.Accepts(request))
                return Reject(command, $"Command '{command}' does not accept arguments.");

            if (PrepareChangeOrGetDisabledState() is { } disabled)
                return Reject(command, "wildfire_disabled", disabled);
        }

        try
        {
            return new(route.Run(request), _logSink.Info);
        }
        catch (Exception exception)
        {
            return Reject(command, exception.Message, ReadStateAfterFailure());
        }
    }

    private TimberbornQaCommandState? PrepareChangeOrGetDisabledState()
    {
        if (_stateProvider is ITimberbornQaSimulatorPreflight live)
            return live.PrepareSimulatorChange() ? null : _stateProvider.GetState();

        var state = _stateProvider.GetState();
        return state.WildfireEnabled ? null : state;
    }

    private QaCommandDispatch Reject(string command, string message, TimberbornQaCommandState? state = null)
    {
        var failure = TimberbornQaCommandResult.CreateFailure(
            command, message, state ?? TimberbornQaCommandState.Placeholder, KnownCommands);
        return new(failure, _logSink.Warning);
    }

    private TimberbornQaCommandState ReadStateAfterFailure()
    {
        try { return _stateProvider.GetState(); }
        catch { return TimberbornQaCommandState.Placeholder; }
    }
}
