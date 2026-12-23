namespace Wildfire.Timberborn.FireBell;

public sealed partial class FireBellMobilization
{
    // Only after this bell's entire volunteer search found no shore trip.
    // Permit one backup runner, never a second wave while that crew is out.
    private BellStandby TryOfferBackup(FireBellStation bell, List<Volunteer> waiting)
    {
        var pending = _pending.TankDraws();
        foreach (var volunteer in waiting)
        {
            if (!StillEligible(bell, volunteer)) continue;
            var (_, actor, origin, target) = volunteer;
            var routes = bell.Routes(actor.EntityId, target, tank: true);
            foreach (var candidate in routes.Plan(_field, origin, target, actor.EmergencyTanks(origin, pending)))
            {
                var pickup = new TankPickup(candidate.Input, candidate.Pickup);
                OfferTrip(bell, volunteer, pickup, candidate.Approach, candidate.Input);
                return BellStandby.NoVolunteer;
            }
            bell.Obstruction ??= routes.Obstruction;
        }
        return bell.Obstruction is null ? BellStandby.NoBackup : BellStandby.NoApproach;
    }
}
