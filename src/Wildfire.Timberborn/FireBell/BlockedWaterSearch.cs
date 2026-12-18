using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

// A direct path blocked by smoke earns one small extra search. Remember
// which footings got a walking check, never the water or path result.
// A column that dries up or changes rank cannot hide an untried footing.
internal sealed class BlockedWaterSearch
{
    private const int Limit = 4;
    private readonly HashSet<Vector3> _earlier = new();
    private readonly List<Vector3> _current = new(Limit);
    private (int Cell, Vector3 Origin, Vector3 Stop) _trip;
    private long _revision;
    private bool _exhausted, _more;

    internal void Begin(VolunteerAim target, Vector3 origin, long revision)
    {
        var trip = (target.CellIndex, origin, target.Approach);
        if (_trip != trip) _earlier.Clear();
        else if (_exhausted && revision != _revision)
        {
            if (_more) _earlier.UnionWith(_current);
            else _earlier.Clear();
        }
        _trip = trip;
        _revision = revision;
        _current.Clear();
        _exhausted = _more = false;
    }

    internal bool Skip(Vector3 footing)
    {
        if (_earlier.Contains(footing)) return true;
        if (_current.Count < Limit) return false;
        _more = true;
        return true;
    }

    internal void Checking(Vector3 footing) => _current.Add(footing);

    internal void Exhausted() => _exhausted = true;
}
