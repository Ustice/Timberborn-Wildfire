using Wildfire.Core;

namespace Wildfire.Timberborn.Alerts;

// Only successful player notifications enter this history. Compare horizontal
// distance so the crown and base of a tree do not compete for attention.
internal sealed class FireWarningHistory
{
    private const int Radius = 12;
    internal const uint ReminderTicks = 30;
    private readonly List<(int Cell, uint Tick, bool Building)> _sent = new();
    private FireGrid? _grid;
    internal int? Target { get; private set; }
    private uint _age;
    private bool _knownOrigin;
    private bool _building;
    internal bool Recent => Target.HasValue && _age < ReminderTicks;
    internal bool Unreported => _age == uint.MaxValue;

    internal void Reset(FireGrid? grid)
    {
        _grid = grid;
        _sent.Clear();
        Begin(0);
    }

    internal void Begin(uint tick, bool building = false)
    {
        Target = null;
        _building = building;
        _age = 0;
        _knownOrigin = false;
        if (_sent.Count > 0 && tick < _sent[^1].Tick) _sent.Clear();
        while (_sent.Count > 0 && tick - _sent[0].Tick >= 2 * ReminderTicks)
            _sent.RemoveAt(0);
    }

    internal void Consider(int cell, uint tick, bool knownOrigin)
    {
        // GPU deltas arrive in no particular order. Prefer the least recently
        // reported grove, then a known spark, then a stable cell within a tie.
        bool winsTie = knownOrigin != _knownOrigin ? knownOrigin : cell < Target;
        if (Unreported && !winsTie) return;
        uint age = uint.MaxValue;
        for (int i = _sent.Count - 1; i >= 0; i--)
        {
            // A nearby tree fire must not silence the first building it reaches.
            // A building warning already covers ordinary spread in that area.
            if (_building && !_sent[i].Building) continue;
            if (!Near(cell, _sent[i].Cell)) continue;
            age = tick - _sent[i].Tick;
            break;
        }
        if (Target.HasValue && (age < _age || age == _age && !winsTie)) return;
        _knownOrigin = knownOrigin;
        Target = cell;
        _age = age;
    }

    internal void Sent(uint tick)
    {
        if (Target is { } cell) _sent.Add((cell, tick, _building));
    }

    private bool Near(int cell, int other)
    {
        if (_grid is not { } grid) return cell == other;
        var (x, y, _) = grid.FromIndex(cell);
        var (a, b, _) = grid.FromIndex(other);
        return Math.Abs(x - a) <= Radius && Math.Abs(y - b) <= Radius;
    }
}
