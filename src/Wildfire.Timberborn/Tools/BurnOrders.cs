using System.Globalization;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tools;

/// <summary>Keep intent, never heat. A replacement on the same tile cannot inherit an order.</summary>
internal sealed class BurnOrders
{
    private readonly record struct Order(int Cell, FireSimWind? ReviewedWind, bool NeedsSmoke);
    private Dictionary<Guid, Order> _pending = new();
    private int[]? _submitted;
    public int Count => _pending.Count;
    public IEnumerable<Guid> Owners => _pending.Keys;

    public void Add(IEnumerable<BurnSite> sites, FireSimWind wind)
    {
        if (!ValidWind(wind)) throw new ArgumentException("Expected normalized wind.", nameof(wind));
        foreach (var site in sites)
        {
            bool primed = _pending.TryGetValue(site.Owner, out var order) &&
                order.Cell == site.Cell && !order.NeedsSmoke;
            _pending[site.Owner] = new(site.Cell, wind, NeedsSmoke: !primed);
        }
    }

    // Each pass sees only sites that are still cold, dry and owned by the same object.
    public (int[] Smoke, int[] Sparks, int WindCancelled) Prepare(IEnumerable<BurnSite> current, FireSimWind wind)
    {
        // A rejected dispatch retains the queued inputs. Never append a spark
        // to a wisp waiting for its first successful step.
        if (_submitted != null) return (Array.Empty<int>(), Array.Empty<int>(), 0);
        var next = new Dictionary<Guid, Order>();
        var smoke = new SortedSet<int>();
        var sparks = new SortedSet<int>();
        int cancelled = 0;
        foreach (var site in current)
        {
            if (!_pending.TryGetValue(site.Owner, out var order) || order.Cell != site.Cell) continue;
            if (order.ReviewedWind is { } reviewed && !reviewed.MatchesForIgnition(wind)) cancelled++;
            else if (order.NeedsSmoke)
            {
                smoke.Add(site.Cell);
                next[site.Owner] = order with { NeedsSmoke = false };
            }
            else sparks.Add(site.Cell);
        }
        _pending = next;
        _submitted = sparks.ToArray();
        return (smoke.ToArray(), _submitted, cancelled);
    }

    public int[] Complete()
    {
        var sparks = _submitted;
        _submitted = null;
        return sparks ?? Array.Empty<int>();
    }

    // Two- and five-field saves already promised a spark on the next step.
    // Only orders still waiting for their first wisp need an extra field.
    public string Encode() => string.Join(",", _pending.OrderBy(pair => pair.Key).Select(pair =>
    {
        string site = FormattableString.Invariant($"{pair.Key:N}/{pair.Value.Cell}");
        if (pair.Value.ReviewedWind is not { } wind) return site;
        var reviewed = FormattableString.Invariant($"{site}/{wind.DirectionX:R}/{wind.DirectionY:R}/{wind.Strength:R}");
        return pair.Value.NeedsSmoke ? reviewed + "/smoke" : reviewed;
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
        bool needsSmoke = fields.Length == 6 && fields[5] == "smoke";
        if ((!needsSmoke && fields.Length is not (2 or 5)) || fields[0].Length != 32 ||
            !Guid.TryParseExact(fields[0], "N", out var owner) || owner == Guid.Empty ||
            !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var cell)) return false;
        if (fields.Length == 2) return _pending.TryAdd(owner, new(cell, null, false));
        if (!Read(fields[2], out float x) || !Read(fields[3], out float y) || !Read(fields[4], out float strength))
            return false;
        var wind = new FireSimWind(x, y, strength);
        return ValidWind(wind) && _pending.TryAdd(owner, new(cell, wind, needsSmoke));

        static bool Read(string field, out float number) =>
            float.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

    private static bool ValidWind(FireSimWind wind) => wind == FireSimWind.None ||
        wind.Strength is > 0f and <= 1f &&
        Math.Abs(wind.DirectionX * wind.DirectionX + wind.DirectionY * wind.DirectionY - 1f) <= 0.00001f;
}
