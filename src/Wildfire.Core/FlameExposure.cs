using System.Globalization;

namespace Wildfire.Core;

public readonly record struct FlameContact(Guid Resident, bool Wet)
{
    public bool Insulated { get; init; } = false;
}

/// <summary>One contact per resident per completed step. Only consecutive contacts accumulate.</summary>
public sealed class FlameExposure
{
    private const int Injury = 6;
    private Dictionary<Guid, int> _doses = new();
    private Dictionary<Guid, int> _next = new();
    private uint? _tick;

    // Match the foot and head cells used by FireWalk. Nearby smoke and the
    // last flash from exhausted fuel are not continuing flame contact.
    public static bool Touching(FireGrid grid, ReadOnlySpan<ushort> cells, int x, int y, int z)
    {
        int feet = grid.ToIndex(x, y, z);
        return Active(cells[feet]) ||
            z + 1 < grid.Depth && Active(cells[feet + grid.Width * grid.Height]);
    }

    private static bool Active(ushort cell) => PackedCell.BurningLevel(cell) != 0 && PackedCell.Fuel(cell) != 0;

    public IReadOnlyList<Guid> Advance(uint tick, IReadOnlyList<FlameContact> contacts)
    {
        if (_tick == tick) return Array.Empty<Guid>();
        bool consecutive = _tick.HasValue && unchecked(_tick.Value + 1) == tick;
        List<Guid>? injured = null;
        _next.Clear();
        for (int i = 0; i < contacts.Count; i++)
        {
            var contact = contacts[i];
            // A single protection tier keeps consecutive mixed contacts and
            // old unfinished doses on the same six-point scale.
            int dose = contact.Wet || contact.Insulated ? 2 : 3;
            if (consecutive && _doses.TryGetValue(contact.Resident, out int previous)) dose += previous;
            if (contact.Resident == Guid.Empty || !_next.TryAdd(contact.Resident, dose))
                throw new ArgumentException("Each flame contact needs a distinct resident.", nameof(contacts));
            if (dose >= Injury) (injured ??= new()).Add(contact.Resident);
        }
        if (injured is not null)
            foreach (var id in injured) _next.Remove(id);
        (_next, _doses) = (_doses, _next);
        _tick = tick;
        return injured is null ? Array.Empty<Guid>() : injured;
    }

    public void Clear()
    {
        _tick = null;
        _doses.Clear();
        _next.Clear();
    }

    // Only unfinished contact belongs in a save. The host owns actual injuries.
    public string? Encode() => _doses.Count == 0 ? null :
        _tick!.Value.ToString(CultureInfo.InvariantCulture) + string.Concat(_doses.OrderBy(pair => pair.Key)
            .Select(pair => FormattableString.Invariant($"/{pair.Key:N}/{pair.Value}")));

    public void Restore(string encoded)
    {
        var parts = encoded.Split('/');
        if (parts.Length < 3 || parts.Length % 2 != 1 ||
            !uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint tick))
            throw new FormatException("Invalid flame contact step.");
        _next.Clear();
        for (int i = 1; i < parts.Length; i += 2)
        {
            if (!Guid.TryParseExact(parts[i], "N", out var id) || id == Guid.Empty ||
                !int.TryParse(parts[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int dose) ||
                dose is < 2 or >= Injury || !_next.TryAdd(id, dose))
                throw new FormatException("Invalid resident flame contact.");
        }
        (_next, _doses) = (_doses, _next);
        _tick = tick;
    }
}
