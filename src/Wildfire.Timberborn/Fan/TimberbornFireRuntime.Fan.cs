using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fan;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly List<SmokeFan> _fans = new();
    internal void AddFan(SmokeFan fan) => _fans.Add(fan);
    internal void RemoveFan(SmokeFan fan) => _fans.Remove(fan);

    private void PrepareFans()
    {
        if (_fans.Count == 0 || _ownedSession is not { } session ||
            !FireResponseEnabled || CurrentGrid() is not { } grid) return;
        var steps = session.Simulator.AirSteps;
        FireFieldObservation? field = null;
        Span<Vector3Int> positions = stackalloc Vector3Int[FanDraft.Reach];
        Span<FanCell> line = stackalloc FanCell[FanDraft.Reach];
        int first = (int)(steps.CurrentTick % (uint)_fans.Count);
        for (int n = 0; n < _fans.Count; ++n)
        {
            var fan = _fans[(first + n) % _fans.Count];
            int power = fan.Power;
            if (power == 0) continue;
            int length = fan.Range.Trace(positions);
            if (length < 2) continue;
            if (field is null && !TryObserveFireField(out field)) return;
            int count = 0;
            for (; count < length; ++count)
            {
                var p = positions[count];
                if (!TimberbornEntityComponentCells.IsInsideGrid(p, grid)) break;
                int index = grid.ToIndex(p.x, p.y, p.z);
                if (PackedCell.Terrain(field.Cells[index]) != 0) break;
                line[count] = new(index, WildfireTransportFieldState.Unpack(field.TransportFields[index]));
            }
            steps.OfferFan(fan.Draft, power, line[..count], fan.Commit);
        }
    }
}
