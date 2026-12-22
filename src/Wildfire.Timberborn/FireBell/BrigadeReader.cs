using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

// Read live trips between surveys. A worker belongs to the bell that sent
// them, but an unused bucket can be on its way to a different bell.
internal sealed class BrigadeReader
{
    private readonly Dictionary<BorrowedDutyExecutor, FireBellStation> _active;
    private readonly NativeResourceCoordinator _resources;
    private readonly FireSafetyField _field;
    private readonly Func<FireBellStation, int> _pendingCount;

    internal BrigadeReader(Dictionary<BorrowedDutyExecutor, FireBellStation> active,
        NativeResourceCoordinator resources, FireSafetyField field, Func<FireBellStation, int> pendingCount)
    {
        _active = active;
        _resources = resources;
        _field = field;
        _pendingCount = pendingCount;
    }

    // Resolve on click. A runner can finish or leave the crew between panel updates.
    internal BorrowedDutyExecutor? FindVolunteer(FireBellStation bell)
    {
        BorrowedDutyExecutor? best = null;
        var priority = BucketDuty.None;
        foreach (var (actor, station) in _active)
        {
            if (!ReferenceEquals(station, bell) || !actor) continue;
            var duty = actor.CurrentBucketDuty;
            if (duty <= priority) continue;
            best = actor;
            priority = duty;
            if (priority == BucketDuty.Deliver) return actor;
        }
        // Prefer an incoming full bucket over an empty volunteer walking home.
        if (priority >= BucketDuty.ReturnWater) return best;
        return IncomingBuckets(bell, null).First ?? best;
    }

    // The receiving bell may be a replacement. Only a live walk to this
    // inventory counts. A held bucket with no route stays on the worker.
    private (int Count, BorrowedDutyExecutor? First) IncomingBuckets(FireBellStation bell,
        List<(BorrowedDutyExecutor Actor, BucketDuty Duty)>? pins)
    {
        int count = 0;
        BorrowedDutyExecutor? first = null;
        foreach (var (actor, destination) in _resources.WaterReturns)
        {
            if (!ReferenceEquals(destination, bell.Returns) || !actor || actor.CurrentBucketDuty != BucketDuty.ReturnWater)
                continue;
            first ??= actor;
            count++;
            // A cancelled trip can still be in the crew until the next survey.
            if (pins is not null && (!_active.TryGetValue(actor, out var station) || !ReferenceEquals(station, bell)))
                pins.Add((actor, BucketDuty.ReturnWater));
        }
        return (count, first);
    }

    // Status text alone needs no pin checks or scan of independent return walks.
    internal BrigadeReport Observe(FireBellStation bell) => Read(bell, null);

    internal BrigadeReport Track(FireBellStation bell, List<(BorrowedDutyExecutor Actor, BucketDuty Duty)> pins)
    {
        pins.Clear();
        var report = Read(bell, pins);
        return report with { Incoming = IncomingBuckets(bell, pins).Count };
    }

    private BrigadeReport Read(FireBellStation bell, List<(BorrowedDutyExecutor Actor, BucketDuty Duty)>? pins)
    {
        var activity = new BrigadeActivity();
        bool fetchingTank = false;
        BlockedThrow? turnback = null;
        foreach (var (actor, station) in _active)
        {
            if (!ReferenceEquals(station, bell) || !actor) continue;
            if (pins is not null)
            {
                var duty = actor.CurrentBucketDuty;
                if (duty != BucketDuty.None) pins.Add((actor, duty));
            }
            fetchingTank |= actor.PendingTank is not null;
            bool returningWater = actor.Phase == BorrowedDutyPhase.Returning && actor.RetainedWater;
            if (returningWater) turnback ??= actor.Turnback;
            activity = activity.Include(actor.Phase, returningWater, actor.TakingBypass);
        }
        // A pour can put out the last flame before the next search for volunteers.
        bool burning = activity.Returning == FireBellStation.BrigadeLimit &&
            bell.AlarmCell >= 0 && _field.Ready && _field.CanSuppress(bell.AlarmCell);
        var standby = BrigadePanel.CurrentStandby(bell.Standby, bell.KeeperIssue, ResponseWorkplace.HasDistrict(bell.Workplace));
        return new(activity, standby, _pendingCount(bell), burning)
        {
            KeeperObstruction = standby == BellStandby.AwaitingKeeper ? bell.GetComponent<KeeperEntry>().Obstruction : null,
            FetchingTank = fetchingTank,
            Turnback = turnback
        };
    }
}
