using System.Globalization;
using UnityEngine;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SingletonSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainSystem;

namespace Wildfire.Timberborn.Qa;

public sealed class TimberbornQaCommandFileBridge : ILoadableSingleton, IUnloadableSingleton, IUpdatableSingleton
{
    private const string QaDirectoryName = "WildfireQA";
    private const string InboxFileName = "command-inbox.txt";
    private const string OutboxFileName = "command-outbox.txt";

    private readonly TimberbornQaCommandBridge _commandBridge;
    private readonly TimberbornQaSession _session;
    private readonly string _inboxPath;
    private readonly string _outboxPath;
    private readonly TimberbornFrameProfile _frameProfile = new();
#if WILDFIRE_DEVELOPMENT_QA
    private readonly TimberbornOwnedImportDiagnostics _owned;
    private readonly TimberbornNativeWaterTaintDiagnostics _nativeWater;
#endif

    public TimberbornQaCommandFileBridge(
        TimberbornFireRuntime fireRuntime,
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
        if (fireRuntime is null)
        {
            throw new ArgumentNullException(nameof(fireRuntime));
        }

        _session = session;
#if WILDFIRE_DEVELOPMENT_QA
        _owned = owned;
        _nativeWater = nativeWater;
#endif
        string qaDirectory = Path.Combine(Application.persistentDataPath, QaDirectoryName);
        _inboxPath = Path.Combine(qaDirectory, InboxFileName);
        _outboxPath = Path.Combine(qaDirectory, OutboxFileName);
        _commandBridge = new TimberbornQaCommandBridge(
            fireRuntime,
            fireRuntime,
            fireRuntime,
            fireRuntime,
            fireRuntime,
            fireRuntime,
            new TimberbornQaSoilMoistureMapProbe(
                mapSize,
                terrainService,
                soilMoistureService,
                mapIndexService, columns),
            new UnityTimberbornQaCommandLogSink(),
            fireRuntime,
            fireRuntime,
            fireRuntime,
            fireRuntime,
            access: TimberbornQaCommandPolicy.FromProcessArguments(Environment.GetCommandLineArgs()),
            borrowedDuty: borrowedDuty, session: session);
    }

    public void Load()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_inboxPath) ?? Application.persistentDataPath);
        Debug.Log(
            "wildfire_command_bridge_ready " +
            $"command_access={_commandBridge.AccessMode} " +
            $"inbox={TimberbornQaCommandBridge.FormatToken(_inboxPath)} " +
            $"outbox={TimberbornQaCommandBridge.FormatToken(_outboxPath)} " +
            $"known_commands={TimberbornQaCommandBridge.FormatToken(string.Join(",", _commandBridge.KnownCommands))}");
    }

    public void Unload()
    {
        _frameProfile.Clear();
        _session.Unload();
    }

    public void UpdateSingleton()
    {
        _frameProfile.Sample((double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency);
        _session.Update();
        if (!File.Exists(_inboxPath))
        {
            return;
        }

        try
        {
            string commandText = File.ReadAllText(_inboxPath).Trim();
            File.Delete(_inboxPath);
            TimberbornQaCommandResult result;
            var commandName = commandText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (commandName == TimberbornFrameProfile.Command)
                result = TimberbornQaCommandResult.CreateSuccess(commandName, TimberbornQaCommandState.Placeholder,
                    new[] { TimberbornFrameProfile.Command }, _frameProfile.Execute(commandText));
            else
#if WILDFIRE_DEVELOPMENT_QA
            if (TimberbornNativeWaterTaintDiagnostics.Commands.Contains(commandName, StringComparer.Ordinal))
            {
                if (!TimberbornQaCommandPolicy.CanExecute(_commandBridge.Access, commandText))
                    throw new InvalidOperationException("qa_mutations_disabled");
                result = _nativeWater.Execute(commandText);
            }
            else if (TimberbornOwnedImportDiagnostics.SessionCommands.Contains(commandName, StringComparer.Ordinal))
            {
                if (!TimberbornQaCommandPolicy.CanExecute(_commandBridge.Access, commandText))
                    throw new InvalidOperationException("qa_mutations_disabled");
                result = _owned.ExecuteSession(commandText);
            }
            else
#endif
                result = _commandBridge.Execute(commandText);
            WriteOutbox(result);
        }
        catch (Exception exception)
        {
            TimberbornQaCommandResult failure = TimberbornQaCommandResult.CreateFailure(
                "file_bridge",
                exception.Message,
                TimberbornQaCommandState.Placeholder,
                _commandBridge.KnownCommands);
            Debug.LogWarning(failure.ResultToken);
            WriteOutbox(failure);
        }
    }

    private void WriteOutbox(TimberbornQaCommandResult result)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_outboxPath) ?? Application.persistentDataPath);
        string tempPath = $"{_outboxPath}.tmp";
        string payload =
            result.ResultToken +
            Environment.NewLine +
            $"updated_at_utc={DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)}" +
            Environment.NewLine;

        File.WriteAllText(tempPath, payload);
        if (File.Exists(_outboxPath))
        {
            File.Delete(_outboxPath);
        }

        File.Move(tempPath, _outboxPath);
    }
}
