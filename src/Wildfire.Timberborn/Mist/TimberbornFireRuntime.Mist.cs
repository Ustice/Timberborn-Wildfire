using Timberborn.EntitySystem;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Mist;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly AirResponseOrder<MistTower> _towers = new();
    internal void AddTower(MistTower tower) =>
        _towers.Register(tower.GetComponent<EntityComponent>().EntityId, tower);
    internal void RemoveTower(MistTower tower) =>
        _towers.Remove(tower.GetComponent<EntityComponent>().EntityId, tower);

    private void AgeMist(FireSimStepCoordinator steps)
    {
        if (_towers.Count == 0) return;
        Span<MistColumn> empty = stackalloc MistColumn[MistCurtain.Width];
        empty.Clear();
        for (int n = 0; n < _towers.Count; n++)
        {
            var tower = _towers.At(steps.CurrentTick, n);
            tower.LastDemand = MistDemand.None;
            if (tower.Cloud.Active) steps.OfferMist(tower.Cloud, empty, tower.Commit);
        }
    }

    private void PrepareMist(FireSimStepCoordinator steps, FireGrid grid)
    {
        FireFieldObservation? field = null;
        AshTripSurvey? trips = null;
        Span<MistColumn> strip = stackalloc MistColumn[MistCurtain.Width];
        for (int n = 0; n < _towers.Count; n++)
        {
            var tower = _towers.At(steps.CurrentTick, n);
            tower.LastDemand = MistDemand.None;
            if (!tower.Cloud.Active && !tower.Supplied) continue;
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
                    if (PackedCell.Terrain(field.Cells[upper]) != 0 || !tower.Range.CanSpray(p)) continue;
                    var floor = WildfireTransportFieldState.Unpack(field.TransportFields[lower]);
                    var head = WildfireTransportFieldState.Unpack(field.TransportFields[upper]);
                    bool available = head.Smoke >= MistColumn.SmokePerDeposit &&
                        (!_ashFieldService.TryGetEntry(lower, out var entry) || entry.BoundStrength == 0) &&
                        !(trips ??= _resources.ReadAshTrips()).Reserved(lower, floor.AshContamination);
                    bool hot = PackedCell.Heat(field.Cells[lower]) >= 4 || PackedCell.Heat(field.Cells[upper]) >= 4;
                    strip[i] = new(lower, upper, floor, head, hot, available);
                }
            }
            // A distant fire should not trigger a district stock scan at every
            // staffed tower. Already-paid droplets still work during shortages.
            if (!tower.Cloud.Active)
            {
                tower.LastDemand = MistCurtain.Assess(strip);
                if (tower.LastDemand != MistDemand.Spray || tower.Holding) continue;
            }
            steps.OfferMist(tower.Cloud, strip, tower.Commit);
        }
    }
}
