using System.Globalization;
using Wildfire.Timberborn.Qa;

namespace Wildfire.Timberborn.Tests;

public sealed class QaCommandMailboxTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly Log _log = new();
    private string Inbox => Path.Combine(_folder.FullName, "command-inbox.txt");
    private string Outbox => Path.Combine(_folder.FullName, "command-outbox.txt");

    public void Dispose() => _folder.Delete(true);

    [Fact]
    public void IdlePollLeavesTheLastReplyAloneUntilACompleteRequestArrives()
    {
        var bridge = new TimberbornQaCommandBridge();
        var mailbox = new QaCommandMailbox(_folder.FullName, _log, bridge.KnownCommands, bridge.Dispatch);
        mailbox.Load(bridge.AccessMode);
        File.WriteAllText(Outbox, "previous");
        File.WriteAllText(Inbox + ".next", "  status\n");

        mailbox.Poll();
        Assert.Equal("previous", File.ReadAllText(Outbox));
        File.Move(Inbox + ".next", Inbox);
        mailbox.Poll();

        Assert.False(File.Exists(Inbox));
        Assert.False(File.Exists(Outbox + ".tmp"));
        Assert.Equal(bridge.Execute("status").ResultToken, Reply());
        Assert.Empty(_log.Warnings);
    }

    [Fact]
    public void RequestIsConsumedBeforeDispatchAndAThrownCommandDoesNotPoisonTheNextOne()
    {
        var bridge = new TimberbornQaCommandBridge();
        var seen = new List<string>();
        var mailbox = new QaCommandMailbox(_folder.FullName, _log, bridge.KnownCommands, command =>
        {
            seen.Add(File.Exists(Inbox) ? "still pending" : command);
            if (seen.Count == 1) throw new ArgumentException("invalid duration");
            return bridge.Dispatch(command);
        });

        File.WriteAllText(Inbox, " \tqa-frame-profile\tstart  2\r\n");
        mailbox.Poll();
        var failure = TimberbornQaCommandResult.CreateFailure("file_bridge", "invalid duration",
            TimberbornQaCommandState.Placeholder, bridge.KnownCommands);
        Assert.Equal(failure.ResultToken, Reply());
        Assert.Equal(failure.ResultToken, Assert.Single(_log.Warnings));
        mailbox.Poll();
        File.WriteAllText(Inbox, "  \r\n");
        mailbox.Poll();

        Assert.Equal(["qa-frame-profile\tstart  2", ""], seen);
        Assert.Equal(bridge.Execute("status").ResultToken, Reply());
    }

    [Fact]
    public void TypedReadinessCanBeInspectedBeforeProducingALogLine()
    {
        var bridge = new TimberbornQaCommandBridge(TimberbornQaCommandStateProvider.Placeholder, _log);

        var reply = bridge.Dispatch("qa-readiness");

        Assert.True(reply.Result.Success);
        Assert.False(reply.Result.State.IsLoadedGameReady);
        Assert.Equal(["wildfire_command_request command=qa-readiness"], _log.InfoMessages);
        string line = reply.FormatAndLog();
        Assert.Contains("loaded_game_ready=false", line);
        Assert.Equal(line, _log.InfoMessages[1]);
    }

    [Theory]
    [InlineData("qa-readiness", true)]
    [InlineData("unknown", false)]
    public void PublishedReplyMatchesTheLogAndReportsOnlyOnce(string command, bool accepted)
    {
        var bridge = new TimberbornQaCommandBridge(TimberbornQaCommandStateProvider.Placeholder, _log);
        var mailbox = new QaCommandMailbox(_folder.FullName, _log, bridge.KnownCommands, bridge.Dispatch);
        File.WriteAllText(Inbox, command);

        mailbox.Poll();
        mailbox.Poll();

        Assert.Equal($"wildfire_command_request command={command}", _log.InfoMessages[0]);
        Assert.Equal(accepted ? 2 : 1, _log.InfoMessages.Count);
        Assert.Equal(accepted ? 0 : 1, _log.Warnings.Count);
        Assert.Equal(accepted ? _log.InfoMessages[1] : _log.Warnings[0], Reply());
    }

    [Fact]
    public void BlockedReplyCannotRetryACommandOrDestroyThePreviousReply()
    {
        var bridge = new TimberbornQaCommandBridge();
        int calls = 0;
        var mailbox = new QaCommandMailbox(_folder.FullName, _log, bridge.KnownCommands, command =>
        {
            calls++;
            return bridge.Dispatch(command);
        });
        File.WriteAllText(Outbox, "previous");
        Directory.CreateDirectory(Outbox + ".tmp");
        File.WriteAllText(Inbox, "status");

        mailbox.Poll();
        mailbox.Poll();

        Assert.Equal(1, calls);
        Assert.False(File.Exists(Inbox));
        Assert.Equal("previous", File.ReadAllText(Outbox));
        Assert.Contains("wildfire_command_reply_unavailable command=status", Assert.Single(_log.Warnings));

        Directory.Delete(Outbox + ".tmp");
        File.WriteAllText(Inbox, "help");
        mailbox.Poll();
        Assert.Equal(bridge.Execute("help").ResultToken, Reply());
    }

    private string Reply()
    {
        var lines = File.ReadAllLines(Outbox);
        Assert.Equal(2, lines.Length);
        const string prefix = "updated_at_utc=";
        Assert.StartsWith(prefix, lines[1]);
        var timestamp = DateTime.ParseExact(lines[1][prefix.Length..], "O",
            CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.Equal(DateTimeKind.Utc, timestamp.Kind);
        return lines[0];
    }

    private sealed class Log : ITimberbornQaCommandLogSink
    {
        internal List<string> Warnings { get; } = [];
        internal List<string> InfoMessages { get; } = [];
        public void Info(string message) => InfoMessages.Add(message);
        public void Warning(string message) => Warnings.Add(message);
    }
}
