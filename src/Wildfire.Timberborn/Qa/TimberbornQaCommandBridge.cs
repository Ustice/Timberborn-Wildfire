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
    private readonly Dictionary<string, Route?> _commands = new(StringComparer.OrdinalIgnoreCase);

    public TimberbornQaCommandAccess Access { get; }
    public string AccessMode => TimberbornQaCommandPolicy.Mode(Access);
    public IReadOnlyList<string> KnownCommands { get; }

    internal TimberbornQaCommandBridge(ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaCommandLogSink logSink, TimberbornQaCommandAccess access, QaCommandHandlers handlers)
    {
        _stateProvider = stateProvider ?? throw new ArgumentNullException(nameof(stateProvider));
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        Access = access;

        Register(StatusCommand, _ => ExecuteStatus());
        Register(HelpCommand, _ => ExecuteHelp());
        Register(QaReadinessCommand, _ => ExecuteQaReadiness());
        if (handlers.Soil is { } soil && soil != NullTimberbornQaSoilMoistureMapProbe.Instance)
            Register(QaSoilMoistureRangeCommand, _ => ExecuteQaSoilMoistureRange(soil));
        if (handlers.Ash is { } ash && ash != NullTimberbornQaAshCellProbe.Instance)
            Register(QaAshCellCommand, request => ExecuteQaAshCell(ash, request.Argument));

        RegisterSimulatorChanges(handlers);

        if (handlers.Session is { } session)
            foreach (var name in SessionCommands)
                Register(name, request => ExecuteSession(session, name, request.Text));

        // An unavailable brigade still has an explicit unsupported response,
        // but its commands must not appear in help.
        var borrowedDuty = handlers.Duty;
        foreach (var name in TimberbornQaBorrowedDutyCommands.Names)
            Register(name, request => ExecuteBorrowedDuty(borrowedDuty, request.Name, request.Text),
                advertised: borrowedDuty is not null);

        KnownCommands = Array.AsReadOnly(_commands
            .Where(pair => pair.Value is { Advertised: true })
            .Select(pair => pair.Key)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    private void RegisterSimulatorChanges(QaCommandHandlers handlers)
    {
        if (handlers.Delta is { } delta && delta != NullTimberbornQaDeltaStimulus.Instance)
            RegisterChange(QaDeltaStimulusCommand, arg => ExecuteQaDeltaStimulus(delta, arg),
                TimberbornQaFieldTargetSelectors.IsKnown);
        if (handlers.Burnout is { } burnout && burnout != NullTimberbornQaBuildingBurnoutStimulus.Instance)
            RegisterChange(QaBuildingBurnoutStimulusCommand, _ => ExecuteQaBuildingBurnoutStimulus(burnout));
        if (handlers.Suppression is { } suppression && suppression != NullTimberbornQaWaterSuppressionStimulus.Instance)
            RegisterChange(QaWaterSuppressionStimulusCommand, arg => ExecuteQaWaterSuppressionStimulus(suppression, arg),
                IsWaterTarget);
        if (handlers.AshWater is { } ashWater && ashWater != NullTimberbornQaAshWaterStimulus.Instance)
            RegisterChange(QaAshWaterStimulusCommand, arg => ExecuteQaAshWaterStimulus(ashWater, arg),
                TimberbornQaAshWaterStimulusTargets.IsKnownTarget);
        if (handlers.Duration is { } duration && duration != NullTimberbornQaBurnDurationStimulus.Instance)
            RegisterChange(QaBurnDurationStimulusCommand, arg => ExecuteQaBurnDurationStimulus(duration, arg),
                TimberbornQaBurnDurationStimulusTargets.IsKnownTarget);
        if (handlers.Preset is { } preset && preset != NullTimberbornQaFireSimParameterPresetSelector.Instance)
            RegisterChange(QaFirePresetCommand, arg => ExecuteQaFirePreset(preset, arg),
                name => TimberbornFireSimParameterPresets.TryGet(name, out _));

        // These two handlers supply their own help for an unknown name.
        if (handlers.Inventory is { } inventory && inventory != NullTimberbornQaInventoryAdjuster.Instance)
            RegisterChange(QaAdjustInventoryCommand, arg => ExecuteQaAdjustInventory(inventory, arg), _ => true);
        if (handlers.StoredMaterial is { } storedMaterial && storedMaterial != NullTimberbornQaStoredMaterialStimulus.Instance)
            RegisterChange(QaStoredMaterialStimulusCommand, arg => ExecuteQaStoredMaterialStimulus(storedMaterial, arg), _ => true);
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

    // Access is fixed when the settlement opens. Keep the name of a denied
    // command for its refusal, without retaining a callable handler.
    private void AddRoute(string name, Route route) =>
        _commands.Add(name, TimberbornQaCommandPolicy.CanExecute(Access, name) ? route : null);

    private void Register(string name, Func<Request, TimberbornQaCommandResult> run, bool advertised = true) =>
        AddRoute(name, new Route(run, advertised, ChangesSimulator: false, null));

    private void RegisterChange(string name, Func<string?, TimberbornQaCommandResult> run,
        Func<string, bool>? acceptsArgument = null) =>
        AddRoute(name, new Route(request => run(request.Argument),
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
        if (!_commands.TryGetValue(command, out var registered)) return Reject(command, $"Unknown command '{command}'.");
        if (registered is not { } route) return Reject(command, "qa_mutations_disabled");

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
