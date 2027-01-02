using System.Globalization;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tools;

/// <summary>Keep intent, never heat. A replacement on the same tile cannot inherit an order.</summary>
internal sealed class BurnOrders
{
    // Count committed one-second fire steps, independent of native tick length and game speed.
    private const int SmokeSteps = 5;
    private readonly record struct Order(int Cell, FireSimWind? ReviewedWind, int Remaining);
    private Dictionary<Guid, Order> _pending = new();
    private int[]? _submitted;
    public int Count => _pending.Count;
    public IEnumerable<Guid> Owners => _pending.Keys;

    public void Add(IEnumerable<BurnSite> sites, FireSimWind wind)
    {
        if (!ValidWind(wind)) throw new ArgumentException("Expected normalized wind.", nameof(wind));
        foreach (var site in sites)
        {
            int remaining = _pending.TryGetValue(site.Owner, out var order) && order.Cell == site.Cell
                ? order.Remaining : SmokeSteps;
            _pending[site.Owner] = new(site.Cell, wind, remaining);
        }
    }

    // Each pass sees only sites that are still cold, dry and owned by the same object.
    public (KindlingCue[] Smoke, int[] Sparks, int WindCancelled) Prepare(IEnumerable<BurnSite> current, FireSimWind wind)
    {
        // A rejected dispatch retains the queued inputs. Never append a spark
        // to a wisp waiting for its first successful step.
        if (_submitted != null) return (Array.Empty<KindlingCue>(), Array.Empty<int>(), 0);
        var next = new Dictionary<Guid, Order>();
        var smoke = new SortedDictionary<int, KindlingCue>();
        var sparks = new SortedSet<int>();
        int cancelled = 0;
        foreach (var site in current)
        {
            if (!_pending.TryGetValue(site.Owner, out var order) || order.Cell != site.Cell) continue;
            if (order.ReviewedWind is { } reviewed && !reviewed.MatchesForIgnition(wind)) cancelled++;
            else if (order.Remaining > 0)
            {
                int remaining = order.Remaining - 1;
                if (!smoke.TryGetValue(site.Cell, out var cue) || remaining < cue.Remaining)
                    smoke[site.Cell] = new(site.Cell, remaining);
                next[site.Owner] = order with { Remaining = remaining };
            }
            else sparks.Add(site.Cell);
        }
        _pending = next;
        _submitted = sparks.ToArray();
        return (smoke.Values.ToArray(), _submitted, cancelled);
    }

    public int[] Complete()
    {
        var sparks = _submitted;
        _submitted = null;
        return sparks ?? Array.Empty<int>();
    }

    // Two- and five-field saves already promised a spark on the next step.
    // A sixth field counts down the remaining smoke steps.
    public string Encode() => string.Join(",", _pending.OrderBy(pair => pair.Key).Select(pair =>
    {
        string site = FormattableString.Invariant($"{pair.Key:N}/{pair.Value.Cell}");
        if (pair.Value.ReviewedWind is not { } wind) return site;
        var reviewed = FormattableString.Invariant($"{site}/{wind.DirectionX:R}/{wind.DirectionY:R}/{wind.Strength:R}");
        return pair.Value.Remaining == 0 ? reviewed : FormattableString.Invariant($"{reviewed}/{pair.Value.Remaining}");
    }));

    public bool Restore(string value)
    {
        _submitted = null;
        _pending.Clear();
        if (value.Length == 0) return true;
        foreach (var part in value.Split(','))
        {
            if (TryRestore(part.Split('/'))) continue;
            _pending.Clear();
            return false;
        }
        return true;
    }

    private bool TryRestore(string[] fields)
    {
        if (fields.Length is not (2 or 5 or 6) || fields[0].Length != 32 ||
            !Guid.TryParseExact(fields[0], "N", out var owner) || owner == Guid.Empty ||
            !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var cell)) return false;
        if (fields.Length == 2) return _pending.TryAdd(owner, new(cell, null, 0));
        if (!Read(fields[2], out float x) || !Read(fields[3], out float y) || !Read(fields[4], out float strength))
            return false;
        int remaining = 0;
        if (fields.Length == 6)
        {
            if (fields[5] == "smoke") remaining = 1; // Original one-step lead-in.
            else if (!int.TryParse(fields[5], NumberStyles.None, CultureInfo.InvariantCulture, out remaining) ||
                     remaining is < 1 or > SmokeSteps) return false;
        }
        var wind = new FireSimWind(x, y, strength);
        return ValidWind(wind) && _pending.TryAdd(owner, new(cell, wind, remaining));

        static bool Read(string field, out float number) =>
            float.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

    private static bool ValidWind(FireSimWind wind) => wind == FireSimWind.None ||
        wind.Strength is > 0f and <= 1f &&
        Math.Abs(wind.DirectionX * wind.DirectionX + wind.DirectionY * wind.DirectionY - 1f) <= 0.00001f;
}
