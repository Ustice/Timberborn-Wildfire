using System.Globalization;

namespace Wildfire.Timberborn.Qa;

// One controller publishes a complete request by renaming it into the inbox.
// Consume it before invoking the handler, including when the command fails.
internal sealed class QaCommandMailbox
{
    private readonly string _directory;
    private readonly string _inboxPath;
    private readonly string _outboxPath;
    private readonly ITimberbornQaCommandLogSink _log;
    private readonly IReadOnlyList<string> _knownCommands;
    private readonly Func<string, TimberbornQaCommandResult> _execute;

    internal QaCommandMailbox(string directory, ITimberbornQaCommandLogSink log,
        IReadOnlyList<string> knownCommands, Func<string, TimberbornQaCommandResult> execute)
    {
        _directory = directory;
        _inboxPath = Path.Combine(directory, "command-inbox.txt");
        _outboxPath = Path.Combine(directory, "command-outbox.txt");
        _log = log;
        _knownCommands = knownCommands;
        _execute = execute;
    }

    internal void Load(string accessMode)
    {
        Directory.CreateDirectory(_directory);
        _log.Info(
            "wildfire_command_bridge_ready " +
            $"command_access={accessMode} " +
            $"inbox={TimberbornLog.FormatToken(_inboxPath)} " +
            $"outbox={TimberbornLog.FormatToken(_outboxPath)} " +
            $"known_commands={TimberbornLog.FormatToken(string.Join(",", _knownCommands))}");
    }

    internal void Poll()
    {
        if (!File.Exists(_inboxPath)) return;
        var result = Consume();
        try
        {
            WriteOutbox(result);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // The command may already have changed the settlement. Never retry it here.
            _log.Warning($"wildfire_command_reply_unavailable command={TimberbornLog.FormatToken(result.Command)} " +
                $"exception_type={exception.GetType().Name}");
        }
    }

    private TimberbornQaCommandResult Consume()
    {
        try
        {
            string text = File.ReadAllText(_inboxPath).Trim();
            File.Delete(_inboxPath);
            return _execute(text);
        }
        catch (Exception exception)
        {
            var failure = TimberbornQaCommandResult.CreateFailure(
                "file_bridge", exception.Message, TimberbornQaCommandState.Placeholder, _knownCommands);
            _log.Warning(failure.ResultToken);
            return failure;
        }
    }

    private void WriteOutbox(TimberbornQaCommandResult result)
    {
        Directory.CreateDirectory(_directory);
        string tempPath = $"{_outboxPath}.tmp";
        string payload =
            result.ResultToken +
            Environment.NewLine +
            $"updated_at_utc={DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)}" +
            Environment.NewLine;

        File.WriteAllText(tempPath, payload);
        if (File.Exists(_outboxPath))
            File.Replace(tempPath, _outboxPath, null);
        else
            File.Move(tempPath, _outboxPath);
    }
}
