using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class FireBellMobilization
{
    // The selected bell reports district stock, never a promised trip. Only
    // dispatch checks distance, both legs of the route and competing offers.
    internal static int? CountBackupTanks(FireBellStation bell)
    {
        var district = bell.GetComponent<DistrictBuilding>()?.District;
        if (district is null) return null;
        var registry = district.GetComponent<DistrictInventoryRegistry>();
        int count = 0;
        foreach (var tank in registry.ActiveInventoriesWithStock(WardenEquipment.WaterId))
            if (BorrowedDutyExecutor.HasSpareWater(tank, 0) && BorrowedDutyExecutor.OpenInDistrict(tank, district))
                count++;
        return count;
    }

    // Only after this bell's entire volunteer search found no shore trip.
    // Permit one backup runner, never a second wave while that crew is out.
    private BellStandby TryOfferBackup(FireBellStation bell, List<Volunteer> waiting)
    {
        var pending = PendingTankDraws();
        foreach (var (donor, actor, origin, target) in waiting)
        {
            if (!actor || !Authorized(bell, donor) || _offers.ContainsKey(donor.Workplace) ||
                !actor.CanReceiveWaterOffer(donor.Workplace) || actor.ResponseOrigin != origin) continue;
            var routes = new VolunteerRoutes();
            foreach (var candidate in routes.Plan(_field, origin, target, actor.EmergencyTanks(origin, pending)))
            {
                var trip = new BorrowedWaterTrip(_sources, null, candidate.Pickup, target.CellIndex,
                    candidate.Approach, candidate.Input, () => Authorized(bell, donor)) { Bell = bell, FromTank = true };
                _offers.Add(donor.Workplace, new Offer(bell, donor, actor, trip));
                return BellStandby.NoVolunteer;
            }
            bell.Obstruction ??= routes.Obstruction;
        }
        return bell.Obstruction is null ? BellStandby.NoBackup : BellStandby.NoApproach;
    }

    // Offers are estimates across bells, not reservations against drinking
    // water. Another consumer can use that unit right up to physical pickup.
    private Dictionary<Inventory, int> PendingTankDraws()
    {
        var expected = new Dictionary<Inventory, int>();
        void Expect(Inventory tank)
        {
            expected.TryGetValue(tank, out int ahead);
            expected[tank] = ahead + 1;
        }
        foreach (var offer in _offers.Values)
            if (offer.Trip.FromTank) Expect(offer.Trip.ReturnInventory);
        foreach (var actor in _active.Keys)
            if (actor && actor.PendingTank is { } tank) Expect(tank);
        return expected;
    }
}
