namespace Wildfire.Timberborn.Qa;

// One per settlement. Run on the game thread so selection, saves and fire
// commands all observe the same world, regardless of how a request arrived.
internal sealed class TimberbornQaCommandHost
{
    private readonly TimberbornQaCommandBridge _commandBridge;
    private readonly TimberbornQaSession _session;
    private readonly TimberbornFrameProfile _frameProfile = new();
#if WILDFIRE_DEVELOPMENT_QA
    private readonly TimberbornOwnedImportDiagnostics _owned;
    private readonly TimberbornNativeWaterTaintDiagnostics _nativeWater;
#endif

    internal TimberbornQaCommandHost(
        TimberbornQaRuntimeCommands commands,
        ITimberbornQaSoilMoistureMapProbe soil,
        ITimberbornQaCommandLogSink log,
        ITimberbornQaBorrowedDuty borrowedDuty,
        TimberbornQaSession session
#if WILDFIRE_DEVELOPMENT_QA
        , TimberbornOwnedImportDiagnostics owned, TimberbornNativeWaterTaintDiagnostics nativeWater
#endif
        )
    {
        if (commands is null)
        {
            throw new ArgumentNullException(nameof(commands));
        }

        _session = session;
#if WILDFIRE_DEVELOPMENT_QA
        _owned = owned;
        _nativeWater = nativeWater;
#endif
        var access = TimberbornQaCommandPolicy.FromProcessArguments(Environment.GetCommandLineArgs());
        _commandBridge = commands.CreateBridge(soil, log, access, borrowedDuty, session);
    }

    internal string AccessMode => _commandBridge.AccessMode;
    internal IReadOnlyList<string> KnownCommands => _commandBridge.KnownCommands;

    internal void Unload()
    {
        _frameProfile.Clear();
        _session.Unload();
    }

    // Complete work from the previous update before starting another request.
    internal void Update()
    {
        _frameProfile.SampleCurrentFrame();
        _session.Update();
    }

    internal QaCommandDispatch Dispatch(string commandText)
    {
        var commandName = commandText.Split(new[] { ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (commandName == TimberbornFrameProfile.Command)
            return new(TimberbornQaCommandResult.CreateSuccess(commandName, TimberbornQaCommandState.Placeholder,
                new[] { TimberbornFrameProfile.Command }, _frameProfile.Execute(commandText)));

#if WILDFIRE_DEVELOPMENT_QA
        bool water = TimberbornNativeWaterTaintDiagnostics.Commands.Contains(commandName, StringComparer.Ordinal);
        if (water || TimberbornOwnedImportDiagnostics.SessionCommands.Contains(commandName, StringComparer.Ordinal))
        {
            if (!TimberbornQaCommandPolicy.CanExecute(_commandBridge.Access, commandName))
                throw new InvalidOperationException("qa_mutations_disabled");
            return new(water ? _nativeWater.Execute(commandText) : _owned.ExecuteSession(commandText));
        }
#endif
        return _commandBridge.Dispatch(commandText);
    }
}
