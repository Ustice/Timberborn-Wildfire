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
    private readonly Func<string, QaCommandDispatch> _dispatch;

    internal QaCommandMailbox(string directory, ITimberbornQaCommandLogSink log,
        IReadOnlyList<string> knownCommands, Func<string, QaCommandDispatch> dispatch)
    {
        _directory = directory;
        _inboxPath = Path.Combine(directory, "command-inbox.txt");
        _outboxPath = Path.Combine(directory, "command-outbox.txt");
        _log = log;
        _knownCommands = knownCommands;
        _dispatch = dispatch;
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
        var reply = Consume();
        try
        {
            WriteOutbox(reply.Text);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // The command may already have changed the settlement. Never retry it here.
            _log.Warning($"wildfire_command_reply_unavailable command={TimberbornLog.FormatToken(reply.Command)} " +
                $"exception_type={exception.GetType().Name}");
        }
    }

    private (string Command, string Text) Consume()
    {
        try
        {
            string text = File.ReadAllText(_inboxPath).Trim();
            File.Delete(_inboxPath);
            var reply = _dispatch(text);
            return (reply.Result.Command, reply.FormatAndLog());
        }
        catch (Exception exception)
        {
            var failure = TimberbornQaCommandResult.CreateFailure(
                "file_bridge", exception.Message, TimberbornQaCommandState.Placeholder, _knownCommands);
            var reply = new QaCommandDispatch(failure, _log.Warning);
            return (failure.Command, reply.FormatAndLog());
        }
    }

    private void WriteOutbox(string text)
    {
        Directory.CreateDirectory(_directory);
        string tempPath = $"{_outboxPath}.tmp";
        string payload =
            text +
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
