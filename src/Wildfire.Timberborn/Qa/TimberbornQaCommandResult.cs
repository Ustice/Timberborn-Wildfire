namespace Wildfire.Timberborn.Qa;

public sealed record TimberbornQaCommandResult(
    string Command,
    bool Success,
    string Status,
    TimberbornQaCommandState State,
    IReadOnlyList<string> KnownCommands,
    string Message)
{
    public string ResultToken => QaCommandText.Format(this);

    public static TimberbornQaCommandResult CreateSuccess(
        string command,
        TimberbornQaCommandState state,
        IReadOnlyList<string> knownCommands,
        string message = "ok")
    {
        return new TimberbornQaCommandResult(command, true, "success", state, knownCommands, message);
    }

    public static TimberbornQaCommandResult CreateFailure(
        string command,
        string message,
        TimberbornQaCommandState state,
        IReadOnlyList<string> knownCommands)
    {
        return new TimberbornQaCommandResult(command, false, "failure", state, knownCommands, message);
    }
}

// Dispatch itself needs no text payload. The existing log and file clients
// share one rendering, including the warning for a refused request.
internal readonly record struct QaCommandDispatch(TimberbornQaCommandResult Result, Action<string>? LogReply = null)
{
    internal string FormatAndLog()
    {
        string text = Result.ResultToken;
        LogReply?.Invoke(text);
        return text;
    }
}
