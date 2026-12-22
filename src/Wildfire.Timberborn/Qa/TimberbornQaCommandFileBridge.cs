using UnityEngine;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SingletonSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainSystem;

namespace Wildfire.Timberborn.Qa;

public sealed class TimberbornQaCommandFileBridge : ILoadableSingleton, IUnloadableSingleton, IUpdatableSingleton
{
    private readonly TimberbornQaCommandBridge _commandBridge;
    private readonly TimberbornQaSession _session;
    private readonly QaCommandMailbox _mailbox;
    private readonly TimberbornFrameProfile _frameProfile = new();
#if WILDFIRE_DEVELOPMENT_QA
    private readonly TimberbornOwnedImportDiagnostics _owned;
    private readonly TimberbornNativeWaterTaintDiagnostics _nativeWater;
#endif

    public TimberbornQaCommandFileBridge(
        TimberbornQaRuntimeCommands commands,
        MapSize mapSize,
        ITerrainService terrainService,
        IThreadSafeColumnTerrainMap columns,
        ISoilMoistureService soilMoistureService,
        MapIndexService mapIndexService,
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
        var log = new UnityTimberbornQaCommandLogSink();
        _commandBridge = commands.CreateBridge(
            new TimberbornQaSoilMoistureMapProbe(mapSize, terrainService, soilMoistureService, mapIndexService, columns),
            log,
            TimberbornQaCommandPolicy.FromProcessArguments(Environment.GetCommandLineArgs()),
            borrowedDuty, session);
        _mailbox = new QaCommandMailbox(Path.Combine(Application.persistentDataPath, "WildfireQA"),
            log, _commandBridge.KnownCommands, Execute);
    }

    public void Load() => _mailbox.Load(_commandBridge.AccessMode);

    public void Unload()
    {
        _frameProfile.Clear();
        _session.Unload();
    }

    public void UpdateSingleton()
    {
        _frameProfile.Sample((double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency);
        _session.Update();
        _mailbox.Poll();
    }

    private TimberbornQaCommandResult Execute(string commandText)
    {
        var commandName = commandText.Split(new[] { ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (commandName == TimberbornFrameProfile.Command)
            return TimberbornQaCommandResult.CreateSuccess(commandName, TimberbornQaCommandState.Placeholder,
                new[] { TimberbornFrameProfile.Command }, _frameProfile.Execute(commandText));

#if WILDFIRE_DEVELOPMENT_QA
        bool water = TimberbornNativeWaterTaintDiagnostics.Commands.Contains(commandName, StringComparer.Ordinal);
        if (water || TimberbornOwnedImportDiagnostics.SessionCommands.Contains(commandName, StringComparer.Ordinal))
        {
            if (!TimberbornQaCommandPolicy.CanExecute(_commandBridge.Access, commandName))
                throw new InvalidOperationException("qa_mutations_disabled");
            return water ? _nativeWater.Execute(commandText) : _owned.ExecuteSession(commandText);
        }
#endif
        return _commandBridge.Execute(commandText);
    }
}
