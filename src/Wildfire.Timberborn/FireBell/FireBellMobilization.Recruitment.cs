using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class FireBellMobilization
{
    private readonly record struct Volunteer(FireBrigadeWorkplace Donor, BorrowedDutyExecutor Actor,
        Vector3 Origin, VolunteerAim Target);

    private BellStandby Recruit(FireBellStation bell, Vector3 anchor, int active)
    {
        bool Idle() => active == 0 && PendingCount(bell) == 0;
        bool HasRoom() => active + PendingCount(bell) < FireBellStation.BrigadeLimit;

        var standby = BellStandby.NoVolunteer;
        bool distant = false, nearby = false;
        Volunteer? blocked = null;
        int blockedCount = 0;
        bool considerTanks = bell.AllowTankWater && Idle();
        List<Volunteer>? waiting = null;

        var donors = Roster.Workplaces.Snapshot;
        for (int offset = 0; offset < donors.Length && HasRoom(); offset++)
        {
            var donor = donors[(bell.FirstWorkplace + offset) % donors.Length];
            if (Authorized(bell, donor) && !_offers.ContainsKey(donor.Workplace))
                SurveyWorkplace(donor);
        }

        if (distant && !nearby && Idle()) return BellStandby.OutOfRange;
        if (blocked is { } backup && HasRoom()) TryBlocked(backup);
        if (waiting is not null && Idle()) return TryOfferBackup(bell, waiting);

        // While a runner is out the shore survey says nothing about tank availability.
        return active > 0 && bell.AllowTankWater ? BellStandby.Rechecking : standby;

        void SurveyWorkplace(FireBrigadeWorkplace donor)
        {
            var employees = donor.Workplace.AssignedWorkers.ToArray();
            for (int i = 0; i < employees.Length; i++)
            {
                var worker = employees[(donor.FirstEmployee + i) % employees.Length];
                var actor = worker.GetComponent<BorrowedDutyExecutor>();
                if (actor is null || _active.ContainsKey(actor) || !actor.CanReceiveWaterOffer(donor.Workplace)) continue;
                if (TryRecruit(donor, actor)) return;
            }
        }

        bool TryRecruit(FireBrigadeWorkplace donor, BorrowedDutyExecutor actor)
        {
            var origin = actor.ResponseOrigin;
            if (!InRange(bell, origin))
            {
                distant = true;
                return false;
            }
            nearby = true;
            var aim = _targets.FindVolunteerAim(origin, anchor, FireBellStation.ResponseRange,
                bell.TargetSearch(actor.EntityId));
            if (aim is { Obstruction: null } target)
                return OfferOrWait(new Volunteer(donor, actor, origin, target));

            if (standby == BellStandby.NoVolunteer) standby = BellStandby.NoApproach;
            if (aim is { Obstruction: { } hit } obstructed)
            {
                bell.Obstruction ??= hit;
                if (blockedCount == 0 || blockedCount == bell.NextBlockedVolunteer)
                    blocked = new Volunteer(donor, actor, origin, obstructed);
                blockedCount++;
            }
            return false;
        }

        // A blocked direct walk can still work via a bank. Rotate this
        // one extra shore search so each blocked volunteer gets a turn.
        void TryBlocked(Volunteer volunteer)
        {
            int index = bell.NextBlockedVolunteer < blockedCount ? bell.NextBlockedVolunteer : 0;
            bell.NextBlockedVolunteer = (index + 1) % blockedCount;
            if (StillEligible(bell, volunteer)) OfferOrWait(volunteer);
        }

        bool OfferOrWait(Volunteer volunteer)
        {
            if (TryOfferShore(bell, volunteer, ref standby)) return true;
            if (considerTanks) (waiting ??= new()).Add(volunteer);
            return false;
        }
    }

    // Another employee may have received a call since this worker's first check.
    private bool StillEligible(FireBellStation bell, Volunteer volunteer)
    {
        var (donor, actor, origin, _) = volunteer;
        return actor && Authorized(bell, donor) && !_offers.ContainsKey(donor.Workplace) &&
            actor.CanReceiveWaterOffer(donor.Workplace) && actor.ResponseOrigin == origin;
    }
}
