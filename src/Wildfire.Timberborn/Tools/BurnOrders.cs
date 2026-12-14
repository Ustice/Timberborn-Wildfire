using System.Globalization;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tools;

/// <summary>Keep intent, never heat. A replacement on the same tile cannot inherit an order.</summary>
internal sealed class BurnOrders
{
    private readonly record struct Order(int Cell, FireSimWind? ReviewedWind);
    private readonly Dictionary<Guid, Order> _pending = new();
    public int Count => _pending.Count;
    public IEnumerable<Guid> Owners => _pending.Keys;

    public void Add(IEnumerable<BurnSite> sites, FireSimWind wind)
    {
        if (!ValidWind(wind)) throw new ArgumentException("Expected normalized wind.", nameof(wind));
        foreach (var site in sites) _pending[site.Owner] = new(site.Cell, wind);
    }

    public (int[] Cells, int WindCancelled) TakeMatching(IEnumerable<BurnSite> current, FireSimWind wind)
    {
        var cells = new SortedSet<int>();
        int cancelled = 0;
        foreach (var site in current)
        {
            if (!_pending.TryGetValue(site.Owner, out var order) || order.Cell != site.Cell) continue;
            if (order.ReviewedWind is { } reviewed && !reviewed.MatchesForIgnition(wind)) cancelled++;
            else cells.Add(site.Cell);
        }
        _pending.Clear();
        return (cells.ToArray(), cancelled);
    }

    // Old saves only recorded owner/cell. Preserve those orders under their
    // original checks. Never invent a wind reading or apply it to another order.
    public string Encode() => string.Join(",", _pending.OrderBy(pair => pair.Key).Select(pair =>
    {
        string site = FormattableString.Invariant($"{pair.Key:N}/{pair.Value.Cell}");
        return pair.Value.ReviewedWind is { } wind
            ? FormattableString.Invariant($"{site}/{wind.DirectionX:R}/{wind.DirectionY:R}/{wind.Strength:R}")
            : site;
    }));

    public bool Restore(string value)
    {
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
        if (fields.Length is not (2 or 5) || fields[0].Length != 32 ||
            !Guid.TryParseExact(fields[0], "N", out var owner) || owner == Guid.Empty ||
            !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var cell)) return false;
        if (fields.Length == 2) return _pending.TryAdd(owner, new(cell, null));
        if (!Read(fields[2], out float x) || !Read(fields[3], out float y) || !Read(fields[4], out float strength))
            return false;
        var wind = new FireSimWind(x, y, strength);
        return ValidWind(wind) && _pending.TryAdd(owner, new(cell, wind));

        static bool Read(string field, out float number) =>
            float.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

    private static bool ValidWind(FireSimWind wind) => wind == FireSimWind.None ||
        wind.Strength is > 0f and <= 1f &&
        Math.Abs(wind.DirectionX * wind.DirectionX + wind.DirectionY * wind.DirectionY - 1f) <= 0.00001f;
}
