using Timberborn.InventorySystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// A call belongs to a workplace until one employee accepts. No water
// is reserved and no place in the active crew is taken before then.
internal sealed class PendingBrigadeCalls
{
    private readonly BrigadeAssignments _active;
    private readonly Dictionary<Workplace, Offer> _offers = new();

    internal PendingBrigadeCalls(BrigadeAssignments active) => _active = active;

    internal void Clear() => _offers.Clear();
    internal bool Contains(Workplace workplace) => _offers.ContainsKey(workplace);
    internal void Add(Offer offer) => _offers.Add(offer.Donor.Workplace, offer);

    internal int CountAt(FireBellStation bell)
    {
        int count = 0;
        foreach (var offer in _offers.Values)
            if (ReferenceEquals(offer.Bell, bell)) count++;
        return count;
    }

    // Rotate at most one unanswered call per bell after the field advances.
    // Keep the others available while Timberborn finishes the workers' jobs.
    internal void Rotate(FireBellStation bell, FireSafetyField field, FireBellRoster roster)
    {
        if (_offers.Count == 0) return;
        long revision = field.Revision;
        if (bell.LastRotation == revision) return;
        int pending = CountAt(bell);
        if (pending == 0 || !field.Ready || !bell.HasKeeper) return;
        bool otherWorkplaces = bell.Staffing.Staffed > pending;
        Offer? oldest = null;
        foreach (var offer in _offers.Values)
        {
            if (!ReferenceEquals(offer.Bell, bell) || offer.Revision == revision || !offer.Donor ||
                (!otherWorkplaces && offer.Donor.Workplace.AssignedWorkers.Count < 2)) continue;
            if (oldest is null || offer.Revision < oldest.Revision) oldest = offer;
        }
        if (oldest is null) return;
        _offers.Remove(oldest.Donor.Workplace);
        bell.LastRotation = revision;
        bell.FirstWorkplace = Array.IndexOf(roster.Workplaces.Snapshot, oldest.Donor) + 1;
        oldest.Donor.StartAfter(oldest.Actor);
    }

    // Survey the shore again before authorizing any tank backup.
    internal void DiscardExpired()
    {
        foreach (var (workplace, offer) in _offers.ToArray())
            if (!offer.CanCarryOver) _offers.Remove(workplace);
    }

    internal void PrepareWorkers()
    {
        // The next employee to ask for work may be a new hire. Prepare
        // recovery only at workplaces with an offer, before Decide runs.
        foreach (var workplace in _offers.Keys)
            foreach (var worker in workplace.AssignedWorkers)
                worker.GetComponent<BorrowedDutyExecutor>()?.PrepareWaterOffer(workplace);
    }

    internal bool IsArmedAt(Workplace workplace) => OpenOffer(workplace) is not null;

    private Offer? OpenOffer(Workplace workplace)
    {
        // Every workplace asks each frame, including long after the last alarm.
        if (_offers.Count == 0 || !_offers.TryGetValue(workplace, out var offer)) return null;
        if (!offer.Trip.Authorized) return null;
        if (offer.Trip.FromTank && !offer.Bell.AllowTankWater) return null;
        return _active.CountAt(offer.Bell) < FireBellStation.BrigadeLimit ? offer : null;
    }

    internal bool TryAccept(Workplace workplace, BorrowedDutyExecutor actor)
    {
        if (!actor || OpenOffer(workplace) is not { } offer || _active.Contains(actor)) return false;
        if (offer.TripFor(actor) is not { } trip || !_active.TryLaunch(actor, offer.Bell, workplace, trip)) return false;
        _offers.Remove(workplace);
        offer.Bell.ClearSearch(actor.EntityId);
        return true;
    }

    // Banks sharing a water column compete for the same physical supply.
    internal Dictionary<Vector3Int, int> ShoreDraws() =>
        PendingDraws(static (ShorePickup pickup) => pickup.Source.Coordinate);

    internal Dictionary<Inventory, int> TankDraws() =>
        PendingDraws(static (TankPickup pickup) => pickup.Tank);

    // Recount across all bells for each new offer. These are estimates,
    // never reservations. Only the requested kind of source needs a map.
    private Dictionary<TKey, int> PendingDraws<TPickup, TKey>(Func<TPickup, TKey> source)
        where TPickup : BucketPickup
        where TKey : notnull
    {
        var counts = new Dictionary<TKey, int>();
        foreach (var offer in _offers.Values) Count(offer.Trip.Pickup);
        foreach (var (actor, _) in _active)
            if (actor) Count(actor.PendingPickup);
        return counts;

        void Count(BucketPickup? pickup)
        {
            if (pickup is not TPickup pending) return;
            var key = source(pending);
            counts.TryGetValue(key, out int ahead);
            counts[key] = ahead + 1;
        }
    }

    internal sealed record Offer(FireBellStation Bell, FireBrigadeWorkplace Donor, BorrowedDutyExecutor Actor,
        Vector3 Origin, BorrowedWaterTrip Trip, long Revision)
    {
        internal bool CanCarryOver => !Trip.FromTank && Trip.Authorized && Actor &&
            Bell.Covers(Actor.ResponseOrigin) && Actor.WaterOfferUsable(Donor.Workplace, Trip);

        // A coworker setting out from a different place needs a fresh
        // return route. Only a new survey can authorize tank use there.
        internal BorrowedWaterTrip? TripFor(BorrowedDutyExecutor worker)
        {
            var from = worker.ResponseOrigin;
            if (!Bell.Covers(from)) return null;
            if (ReferenceEquals(Actor, worker) || from.Equals(Origin)) return Trip;
            if (Trip.FromTank || !worker.CanReceiveWaterOffer(Donor.Workplace) ||
                worker.FindReturnInventory(from, Bell) is not { } storage) return null;
            return Trip with { ReturnInventory = storage };
        }
    }
}
