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

        var survey = new BrigadeSurvey<Volunteer>(considerTanks: bell.AllowTankWater && Idle());
        var donors = Roster.Workplaces.Snapshot;
        for (int offset = 0; offset < donors.Length && HasRoom(); offset++)
        {
            var donor = donors[(bell.FirstWorkplace + offset) % donors.Length];
            if (Authorized(bell, donor) && !_pending.Contains(donor.Workplace))
                SurveyWorkplace(donor);
        }

        if (survey.OnlyDistant && Idle()) return BellStandby.OutOfRange;

        // A blocked direct walk may still work via a bank. Try one alternate
        // before resorting to tank water, rotating across surveys.
        if (survey.Detour is { } alternate && HasRoom())
        {
            bell.NextBlockedVolunteer = survey.NextTurn;
            if (StillEligible(bell, alternate)) TryShore(alternate);
        }

        // Even one fresh shore call at another workplace rules out a tank.
        if (survey.BackupCandidates is { } waiting && Idle())
        {
            if (TryOfferBackup(bell, waiting)) return BellStandby.NoVolunteer;
            if (bell.Obstruction is not null) return BellStandby.NoApproach;
            // Without a place to return a bucket, nobody even checked the shore.
            return survey.Standby == BellStandby.NoStorage ? BellStandby.NoStorage : BellStandby.NoBackup;
        }

        // While a runner is out the shore survey says nothing about tank availability.
        return active > 0 && bell.AllowTankWater ? BellStandby.Rechecking : survey.Standby;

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
                survey.OutsideRange();
                return false;
            }
            var aim = _targets.FindVolunteerAim(origin, anchor, FireBellStation.ResponseRange,
                bell.TargetSearch(actor.EntityId));
            if (aim is { Obstruction: null } target)
                return TryShore(new Volunteer(donor, actor, origin, target));

            if (aim is { Obstruction: { } hit } obstructed)
            {
                bell.Obstruction ??= hit;
                survey.ConsiderDetour(new Volunteer(donor, actor, origin, obstructed), bell.NextBlockedVolunteer);
            }
            else survey.MissedApproach();
            return false;
        }

        bool TryShore(Volunteer volunteer) => survey.RecordShore(volunteer, OfferShore(bell, volunteer));
    }

    // Another employee may have received a call since this worker's first check.
    private bool StillEligible(FireBellStation bell, Volunteer volunteer)
    {
        var (donor, actor, origin, _) = volunteer;
        return actor && Authorized(bell, donor) && !_pending.Contains(donor.Workplace) &&
            actor.CanReceiveWaterOffer(donor.Workplace) && actor.ResponseOrigin == origin;
    }
}
