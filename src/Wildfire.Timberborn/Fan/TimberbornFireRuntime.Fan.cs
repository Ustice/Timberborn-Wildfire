using Timberborn.EntitySystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fan;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly AirResponseOrder<SmokeFan> _fans = new();
    internal void AddFan(SmokeFan fan) =>
        _fans.Register(fan.GetComponent<EntityComponent>().EntityId, fan);
    internal void RemoveFan(SmokeFan fan) =>
        _fans.Remove(fan.GetComponent<EntityComponent>().EntityId, fan);

    private void PrepareFans(FireSimStepCoordinator steps, FireGrid grid)
    {
        FireFieldObservation? field = null;
        Span<Vector3Int> positions = stackalloc Vector3Int[FanDraft.Reach];
        Span<FanCell> line = stackalloc FanCell[FanDraft.Reach];
        for (int n = 0; n < _fans.Count; ++n)
        {
            var fan = _fans.At(steps.CurrentTick, n);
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
