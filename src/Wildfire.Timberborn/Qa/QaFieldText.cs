using System.Globalization;

namespace Wildfire.Timberborn.Qa;

internal static class QaFieldText
{
    internal static string FormatNumber(long? value) =>
        value?.ToString(CultureInfo.InvariantCulture) ?? "placeholder";

    internal static string FormatFloat(float? value) =>
        value?.ToString("0.###", CultureInfo.InvariantCulture) ?? "placeholder";
}
