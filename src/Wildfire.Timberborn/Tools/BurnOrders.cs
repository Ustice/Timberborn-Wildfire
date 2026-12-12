using System.Globalization;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tools;

/// <summary>Keep intent, never heat. A replacement on the same tile cannot inherit an order.</summary>
internal sealed class BurnOrders
{
    private readonly Dictionary<Guid, int> _pending = new();
    public int Count => _pending.Count;
    public IEnumerable<Guid> Owners => _pending.Keys;

    public void Add(IEnumerable<BurnSite> sites)
    {
        foreach (var site in sites) _pending[site.Owner] = site.Cell;
    }

    public int[] TakeMatching(IEnumerable<BurnSite> current)
    {
        var cells = current.Where(site => _pending.TryGetValue(site.Owner, out int cell) && cell == site.Cell)
            .Select(site => site.Cell).Distinct().OrderBy(cell => cell).ToArray();
        _pending.Clear();
        return cells;
    }

    public string Encode() => string.Join(",", _pending.OrderBy(pair => pair.Key)
        .Select(pair => FormattableString.Invariant($"{pair.Key:N}/{pair.Value}")));

    public bool Restore(string value)
    {
        _pending.Clear();
        if (value.Length == 0) return true;
        foreach (var part in value.Split(','))
        {
            if (part.Length < 34 || part[32] != '/' || !Guid.TryParseExact(part.Substring(0, 32), "N", out var owner) ||
                owner == Guid.Empty || !int.TryParse(part.Substring(33), NumberStyles.None, CultureInfo.InvariantCulture,
                    out var cell) || !_pending.TryAdd(owner, cell))
            {
                _pending.Clear();
                return false;
            }
        }
        return true;
    }
}
