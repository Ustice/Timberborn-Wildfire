namespace Wildfire.Timberborn.Runtime;

internal static class TimberbornLog
{
    internal static string FormatToken(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "placeholder"
            : value.Replace(' ', '_').Replace('"', '\'');
    }
}
