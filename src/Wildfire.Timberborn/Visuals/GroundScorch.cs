using System.IO;
using Wildfire.Core;

namespace Wildfire.Timberborn.Visuals;

internal readonly record struct ScorchMark(int Index, int Level);

// A faint remnant belongs to the stump. Accumulated heat belongs to the
// ground and weathers away even if the plant has already been removed.
internal sealed class GroundScorch
{
    private const int Threshold = 2;
    private const int DailyLoss = 8;
    private const int MaxDose = 48;
    private readonly Dictionary<Guid, int> _roots = new();
    private readonly Dictionary<int, int> _dose = new();
    private readonly HashSet<int> _hot = new();
    private readonly List<int> _scratch = new();
    private int _day;
    private ScorchMark[]? _cells = Array.Empty<ScorchMark>();

    private PathScorch? _paths;
    private PathPatch[]? _patches;
    internal PathPatch[] PathPatches => _paths is null ? Array.Empty<PathPatch>()
        : _patches ??= _paths.Patches(Cells, _dose);
    internal string? EncodePaths() => _paths?.Encode();

    internal void BindPaths(FireGrid grid, Func<int, bool> onGround,
        IEnumerable<(int Index, Guid Id)> paths, string? saved)
    {
        _paths = new(grid, onGround);
        foreach (var (index, id) in paths) _paths.Set(index, id, true, false);
        _paths.Restore(saved);
        Invalidate();
    }

    internal void SetPath(int index, Guid id, bool present)
    {
        if (_paths?.Set(index, id, present, _dose.ContainsKey(index)) == true &&
            (_dose.Count != 0 || _roots.Count != 0)) Invalidate();
    }

    private void Invalidate()
    {
        _cells = null;
        _patches = null;
    }

    internal bool Dirty => _cells is null;
    internal ScorchMark[] Cells => _cells ??= Marks();

    private ScorchMark[] Marks()
    {
        var visible = new Dictionary<int, int>(_dose.Count + _roots.Count);
        foreach (int index in _roots.Values) visible[index] = 2;
        foreach (var entry in _dose)
            visible[entry.Key] = Math.Max(visible.GetValueOrDefault(entry.Key), Level(entry.Value));
        var result = new ScorchMark[visible.Count];
        int i = 0;
        foreach (var entry in visible) result[i++] = new(entry.Key, entry.Value);
        return result;
    }

    internal void Record(Guid owner, int cell)
    {
        if (_roots.TryGetValue(owner, out int before) && before == cell) return;
        _roots[owner] = cell;
        Invalidate();
    }

    internal void Remove(Guid owner)
    {
        if (_roots.Remove(owner)) Invalidate();
    }

    // Deltas identify candidates. Check the final field once per active tile
    // so steady temperatures count and multiple writes never double charge.
    internal void Advance(ReadOnlySpan<CellDelta> changes, IReadOnlyList<ushort> field,
        int day, Func<int, bool> onGround)
    {
        if (day > _day) Weather(day, onGround);
        _day = day;
        foreach (var change in changes)
        {
            int index = change.CellIndex;
            if (PackedCell.Heat(change.NewCell) >= Threshold && !_hot.Contains(index) && onGround(index))
                _hot.Add(index);
        }

        _scratch.Clear();
        foreach (int index in _hot)
        {
            ushort cell = field[index];
            int heat = PackedCell.Heat(cell);
            if (heat < Threshold || PackedCell.Water(cell) > 0)
            {
                _scratch.Add(index);
                continue;
            }
            if (_paths?.ForgetPaving(index) == true) Invalidate();
            int before = _dose.GetValueOrDefault(index);
            // Weak heat beside the fire can leave a light stain, but even
            // prolonged warmth must never blacken it or bleach an older burn.
            int ceiling = Math.Min(MaxDose, heat * DailyLoss);
            if (before >= ceiling) continue;
            int after = Math.Min(ceiling, before + Math.Max(1, heat - 4));
            _dose[index] = after;
            if (Level(before) != Level(after)) Invalidate();
        }
        foreach (int index in _scratch) _hot.Remove(index);
    }

    private static int Level(int dose) => (dose + DailyLoss - 1) / DailyLoss;

    private void Weather(int day, Func<int, bool> onGround)
    {
        if (_dose.Count == 0) return;
        _scratch.Clear();
        _scratch.AddRange(_dose.Keys);
        int loss = Math.Min(day - _day, MaxDose / DailyLoss) * DailyLoss;
        foreach (int index in _scratch)
        {
            if (!onGround(index))
            {
                _hot.Remove(index);
                _dose.Remove(index);
            }
            else if (_hot.Contains(index)) continue;
            else if (_dose[index] <= loss) _dose.Remove(index);
            else _dose[index] -= loss;
            if (!_dose.ContainsKey(index)) _paths?.ForgetPaving(index);
            Invalidate();
        }
    }

    // Optional cosmetic state. Save only touched tiles, with one bit for
    // continuing heat on reload. The native day clock resumes at this same day.
    internal string? Encode()
    {
        if (_dose.Count == 0) return null;
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(_day);
        foreach (int index in _dose.Keys.OrderBy(x => x))
        {
            writer.Write(index);
            writer.Write((byte)(_dose[index] | (_hot.Contains(index) ? 128 : 0)));
        }
        return Convert.ToBase64String(buffer.ToArray());
    }

    internal bool Restore(string encoded, int count)
    {
        if (encoded.Length > 12L + 7L * count) return false;
        byte[] data;
        try { data = Convert.FromBase64String(encoded); }
        catch (FormatException) { return false; }
        if (data.Length < 9 || (data.Length - 4) % 5 != 0) return false;
        int day = BitConverter.ToInt32(data, 0);
        if (day < 0) return false;
        int previous = -1;
        for (int i = 4; i < data.Length; i += 5)
        {
            int index = BitConverter.ToInt32(data, i);
            if (index <= previous || index >= count || (data[i + 4] & 127) is 0 or > MaxDose) return false;
            previous = index;
        }
        _day = day;
        _dose.Clear();
        _hot.Clear();
        for (int i = 4; i < data.Length; i += 5)
        {
            int index = BitConverter.ToInt32(data, i);
            _dose.Add(index, data[i + 4] & 127);
            if ((data[i + 4] & 128) != 0) _hot.Add(index);
        }
        Invalidate();
        return true;
    }

    internal void Clear()
    {
        _paths = null;
        _patches = null;
        _roots.Clear();
        _dose.Clear();
        _hot.Clear();
        _scratch.Clear();
        _cells = Array.Empty<ScorchMark>();
        _day = 0;
    }
}
