using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Mist;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly List<MistTower> _towers = new();
    internal void AddTower(MistTower tower) => _towers.Add(tower);
    internal void RemoveTower(MistTower tower) => _towers.Remove(tower);

    private void AgeMist(FireSimStepCoordinator steps)
    {
        if (_towers.Count == 0) return;
        Span<MistColumn> empty = stackalloc MistColumn[MistCurtain.Width];
        empty.Clear();
        foreach (var tower in _towers)
            if (tower.Cloud.Active) steps.OfferMist(tower.Cloud, empty, tower.Commit);
    }

    private void PrepareMist(FireSimStepCoordinator steps, FireGrid grid, IThreadSafeWaterMap water)
    {
        if (_onGround is null) return;
        FireFieldObservation? field = null;
        AshTripSurvey? trips = null;
        Span<MistColumn> strip = stackalloc MistColumn[MistCurtain.Width];
        int first = (int)(steps.CurrentTick % (uint)_towers.Count);
        for (int n = 0; n < _towers.Count; n++)
        {
            var tower = _towers[(first + n) % _towers.Count];
            if (!tower.Cloud.Active && !tower.Ready) continue;
            if (field is null && !TryObserveFireField(out field)) return;
            strip.Clear();
            if (tower.TryLine(out var start, out var across))
            {
                for (int i = 0; i < strip.Length; i++)
                {
                    var p = start + across * i;
                    if (!TimberbornEntityComponentCells.IsInsideGrid(p, grid) || p.z + 1 >= grid.Depth) continue;
                    int lower = grid.ToIndex(p.x, p.y, p.z);
                    int upper = lower + grid.Width * grid.Height;
                    if (PackedCell.Terrain(field.Cells[upper]) != 0 || !_onGround(lower) ||
                        water.CellIsUnderwater(p)) continue;
                    var floor = WildfireTransportFieldState.Unpack(field.TransportFields[lower]);
                    var head = WildfireTransportFieldState.Unpack(field.TransportFields[upper]);
                    bool available = head.Smoke > 0 &&
                        (!_ashFieldService.TryGetEntry(lower, out var entry) || entry.BoundStrength == 0) &&
                        !(trips ??= _resources.ReadAshTrips()).Reserved(lower, floor.AshContamination);
                    bool hot = PackedCell.Heat(field.Cells[lower]) >= 4 || PackedCell.Heat(field.Cells[upper]) >= 4;
                    strip[i] = new(lower, upper, floor, head, hot, available);
                }
            }
            steps.OfferMist(tower.Cloud, strip, tower.Commit);
        }
    }
}
