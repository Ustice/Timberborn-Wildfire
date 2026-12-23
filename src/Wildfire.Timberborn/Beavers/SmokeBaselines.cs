using System.Globalization;

namespace Wildfire.Timberborn.Beavers;

// A native WorkingSpeed bonus is additive. Keep the scale of Wildfire's
// contribution for this episode, never the worker's total or other modifiers.
internal static class SmokeBaselines
{
    internal static string Encode(IEnumerable<(string Id, float Baseline)> penalties) =>
        string.Join("/", penalties.OrderBy(p => p.Id, StringComparer.Ordinal)
            .Select(p => FormattableString.Invariant($"{p.Id}:{Check(p.Baseline):R}")));

    internal static Dictionary<string, float?> Decode(string saved,
        IEnumerable<TimberbornBeaverFieldBehaviorStateEntry> reactions)
    {
        // Some exposed residents have a status but no worker bonus.
        var baselines = reactions.ToDictionary(e => e.BeaverId, _ => (float?)null, StringComparer.Ordinal);
        foreach (var row in saved.Split('/'))
        {
            var pair = row.Split(':');
            if (pair.Length != 2 || !baselines.TryGetValue(pair[0], out var prior) || prior.HasValue ||
                !float.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                throw new FormatException("Invalid or unmatched smoke baseline.");
            baselines[pair[0]] = Check(value);
        }
        return baselines;
    }

    // The installed BonusType.WorkingSpeed blueprint caps this multiplier at 1000.
    private static float Check(float value) => value > 0 && value <= 1000f
        ? value : throw new FormatException("Smoke baseline outside the native WorkingSpeed range.");
}
