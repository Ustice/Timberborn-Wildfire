namespace Wildfire.Timberborn.Qa;

public enum TimberbornQaCommandAccess
{
    Diagnostics,
    Development,
}

public static class TimberbornQaCommandPolicy
{
    public const string DevelopmentArgument = "--wildfire-enable-qa-mutations";
    public const string DiagnosticsArgument = "--wildfire-disable-qa-mutations";
#if WILDFIRE_DEVELOPMENT_QA
    public const TimberbornQaCommandAccess BuildDefault = TimberbornQaCommandAccess.Development;
#else
    public const TimberbornQaCommandAccess BuildDefault = TimberbornQaCommandAccess.Diagnostics;
#endif

    private static readonly string[] DiagnosticCommands =
    {
        TimberbornQaCommandBridge.HelpCommand,
        TimberbornQaCommandBridge.StatusCommand,
        TimberbornQaCommandBridge.QaReadinessCommand,
        TimberbornQaCommandBridge.QaSoilMoistureRangeCommand,
        TimberbornQaCommandBridge.QaAshCellCommand,
        TimberbornQaBorrowedDutyCommands.Status,
        TimberbornQaCommandBridge.QaSaveStatusCommand,
        TimberbornFrameProfile.Command,
    };

    public static TimberbornQaCommandAccess FromProcessArguments(
        IEnumerable<string> arguments, TimberbornQaCommandAccess defaultAccess = BuildDefault)
    {
        var flags = new HashSet<string>(arguments, StringComparer.Ordinal);
        if (flags.Contains(DiagnosticsArgument)) return TimberbornQaCommandAccess.Diagnostics;
        return flags.Contains(DevelopmentArgument) ? TimberbornQaCommandAccess.Development : defaultAccess;
    }

    public static string Mode(TimberbornQaCommandAccess access) =>
        access == TimberbornQaCommandAccess.Development ? "development" : "diagnostics";

    // An explicit diagnostic allowlist keeps future commands gated, including commands
    // named "readiness" that might prepare fixtures or alter inventories.
    public static bool CanExecute(TimberbornQaCommandAccess access, string command) =>
        access == TimberbornQaCommandAccess.Development ||
        DiagnosticCommands.Contains(command, StringComparer.OrdinalIgnoreCase);
}
