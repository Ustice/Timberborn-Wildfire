using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Fan;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Mist;
using Wildfire.Timberborn.Ignition;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

// Sample finished devices in saved order. The simulator resolves competition
// for the same cells and commits each device only after a successful step.
internal sealed class SmokeControls
{
    private readonly Func<FireFieldObservation?> _observe;
    private readonly TimberbornAshFieldService _ashFieldService;
    private readonly NativeResourceCoordinator _resources;

    internal SmokeControls(Func<FireFieldObservation?> observe, TimberbornAshFieldService ashFieldService,
        NativeResourceCoordinator resources)
    {
        _observe = observe;
        _ashFieldService = ashFieldService;
        _resources = resources;
    }

    internal AirResponseOrder<MistTower> Towers { get; } = new();
    internal AirResponseOrder<SmokeFan> Fans { get; } = new();
    internal AirResponseOrder<WorkshopExhaust> Chimneys { get; } = new();
    internal bool HasDevices => Towers.Count != 0 || Fans.Count != 0;

    private readonly List<WorkshopExhaust> _venting = new();

    internal void PrepareExhaust(TimberbornComputeFireSimulator simulator, FireGrid grid)
    {
        var steps = simulator.AirSteps;
        for (int i = 0; i < Chimneys.Count; i++)
        {
            var chimney = Chimneys.At(i);
            if (!chimney.Ready) continue;
            _venting.Add(chimney);
            if (chimney.Outlet(grid) is not int index) continue;
            if (steps.TryBorrowSettledField(simulator, steps.CurrentTick, out var cells, out var transport))
                steps.OfferExhaust(index, cells[index], WildfireTransportFieldState.Unpack(transport[index]));
        }
    }

    internal void FinishExhaust(bool advanced)
    {
        if (advanced)
            foreach (var chimney in _venting) chimney.Complete();
        _venting.Clear();
    }

    internal void Prepare(FireSimStepCoordinator steps, FireGrid grid)
    {
        if (Towers.Count > 0) PrepareMist(steps, grid);
        if (Fans.Count > 0) PrepareFans(steps, grid);
    }

    internal void AgeMist(FireSimStepCoordinator steps)
    {
        if (Towers.Count == 0) return;
        Span<MistColumn> empty = stackalloc MistColumn[MistCurtain.Width];
        empty.Clear();
        for (int n = 0; n < Towers.Count; n++)
        {
            var tower = Towers.At(n);
            tower.LastDemand = MistDemand.None;
            if (tower.Cloud.Active) steps.OfferMist(tower.Cloud, empty, tower.Commit);
        }
    }

    private void PrepareMist(FireSimStepCoordinator steps, FireGrid grid)
    {
        FireFieldObservation? field = null;
        AshTripSurvey? trips = null;
        Span<MistColumn> strip = stackalloc MistColumn[MistCurtain.Width];
        for (int n = 0; n < Towers.Count; n++)
        {
            var tower = Towers.At(n);
            tower.LastDemand = MistDemand.None;
            if (!tower.Cloud.Active && !tower.Supplied) continue;
            field ??= _observe();
            if (field is null) return;
            SampleMist(tower, grid, field, strip, ref trips);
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

    private void SampleMist(MistTower tower, FireGrid grid, FireFieldObservation field,
        Span<MistColumn> strip, ref AshTripSurvey? trips)
    {
        // A blocked row still ages a paid cloud. Never carry over another
        // tower's columns, even when the new row has no valid entrance.
        strip.Clear();
        if (!tower.TryLine(out var start, out var across)) return;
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

    private void PrepareFans(FireSimStepCoordinator steps, FireGrid grid)
    {
        FireFieldObservation? field = null;
        Span<FanCell> line = stackalloc FanCell[FanDraft.Reach];
        for (int n = 0; n < Fans.Count; ++n)
        {
            var fan = Fans.At(n);
            int power = fan.Power;
            if (power == 0) continue;
            var path = fan.Range.CurrentLine();
            if (path.Count < 2) continue;
            field ??= _observe();
            if (field is null) return;
            int count = path.Sample(grid, field, line);
            steps.OfferFan(fan.Draft, power, line[..count], fan.Commit);
        }
    }
}
