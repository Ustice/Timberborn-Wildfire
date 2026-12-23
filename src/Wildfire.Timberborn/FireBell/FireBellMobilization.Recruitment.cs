using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class FireBellMobilization
{
    private readonly record struct Volunteer(FireBrigadeWorkplace Donor, BorrowedDutyExecutor Actor,
        Vector3 Origin, VolunteerAim Target);

    private BellStandby Recruit(FireBellStation bell, Vector3 anchor, int active)
    {
        bool Idle() => active == 0 && _pending.CountAt(bell) == 0;
        bool HasRoom() => active + _pending.CountAt(bell) < FireBellStation.BrigadeLimit;

        var standby = BellStandby.NoVolunteer;
        bool distant = false, nearby = false;
        var detour = new DetourSearch();
        bool considerTanks = bell.AllowTankWater && Idle();
        List<Volunteer>? waiting = null;

        var donors = Roster.Workplaces.Snapshot;
        for (int offset = 0; offset < donors.Length && HasRoom(); offset++)
        {
            var donor = donors[(bell.FirstWorkplace + offset) % donors.Length];
            if (Authorized(bell, donor) && !_pending.Contains(donor.Workplace))
                SurveyWorkplace(donor);
        }

        if (distant && !nearby && Idle()) return BellStandby.OutOfRange;

        // A blocked direct walk may still work via a bank. Try one alternate
        // before resorting to tank water, rotating across surveys.
        if (detour.Candidate is { } alternate && HasRoom())
        {
            bell.NextBlockedVolunteer = detour.NextTurn;
            if (StillEligible(bell, alternate)) OfferOrWait(alternate);
        }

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
                if (actor is null || _active.Contains(actor) || !actor.CanReceiveWaterOffer(donor.Workplace)) continue;
                if (TryRecruit(donor, actor)) return;
            }
        }

        bool TryRecruit(FireBrigadeWorkplace donor, BorrowedDutyExecutor actor)
        {
            var origin = actor.ResponseOrigin;
            if (!bell.Covers(origin))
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
                detour.Consider(new Volunteer(donor, actor, origin, obstructed), bell.NextBlockedVolunteer);
            }
            return false;
        }

        bool OfferOrWait(Volunteer volunteer)
        {
            if (TryOfferShore(bell, volunteer, ref standby)) return true;
            if (considerTanks) (waiting ??= new()).Add(volunteer);
            return false;
        }
    }

    // If the previous turn no longer exists after a shift change, start over
    // with the first candidate. No list of blocked workers is needed.
    private struct DetourSearch
    {
        private int _count, _chosen;
        public Volunteer? Candidate { get; private set; }
        public int NextTurn => _chosen + 1 < _count ? _chosen + 1 : 0;

        public void Consider(Volunteer worker, int turn)
        {
            int index = _count++;
            if (index != 0 && index != turn) return;
            _chosen = index;
            Candidate = worker;
        }
    }

    // Another employee may have received a call since this worker's first check.
    private bool StillEligible(FireBellStation bell, Volunteer volunteer)
    {
        var (donor, actor, origin, _) = volunteer;
        return actor && Authorized(bell, donor) && !_pending.Contains(donor.Workplace) &&
            actor.CanReceiveWaterOffer(donor.Workplace) && actor.ResponseOrigin == origin;
    }
}
