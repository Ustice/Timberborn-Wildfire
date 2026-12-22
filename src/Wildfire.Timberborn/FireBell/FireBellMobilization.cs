using Timberborn.InventorySystem;
using Timberborn.GameDistricts;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Normal bell offers; native workplace arbitration decides when an employee can accept.</summary>
public sealed partial class FireBellMobilization : IUpdatableSingleton, IUnloadableSingleton
{
    internal FireBellRoster Roster { get; }
    internal BrigadeReader Crew { get; }
    private readonly FireSafetyField _field;
    private readonly WardenTargetSelector _targets;
    private readonly NaturalWaterSourceFactory _sources;
    private readonly NaturalWaterSourceShore _shore;
    private readonly NativeResourceCoordinator _resources;
    private readonly Dictionary<Workplace, Offer> _offers = new();
    private readonly BrigadeAssignments _active = new();
    private float _nextRefresh;
    private bool _failed;

    internal FireBellMobilization(FireBellRoster roster, FireSafetyField field, WardenTargetSelector targets,
        NaturalWaterSourceFactory sources, NaturalWaterSourceShore shore, NativeResourceCoordinator resources)
    {
        Roster = roster;
        _field = field;
        _targets = targets;
        _sources = sources;
        _shore = shore;
        _resources = resources;
        Crew = new(_active, resources, field, PendingCount);
    }

    public void Unload()
    {
        _offers.Clear();
        _active.Clear();
        Roster.Bells.Clear();
        Roster.Workplaces.Clear();
        _failed = false;
        _nextRefresh = 0;
    }

    public void UpdateSingleton()
    {
        _active.Refresh(_field);
        if (_failed || Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + .5f;
        var bells = Roster.Bells.Snapshot;
        try
        {
            foreach (var bell in bells)
            {
                if (!bell || !bell.Finished) continue;
                bell.BeginSurvey();
                if (_offers.Count > 0) PassUnansweredCall(bell);
            }
            // Always survey the shore again before authorizing tank backup.
            foreach (var pair in _offers.ToArray())
                if (pair.Value.Trip.FromTank || !OfferUsable(pair.Value)) _offers.Remove(pair.Key);
            foreach (var bell in bells)
                if (bell && bell.Finished) bell.Standby = Prepare(bell);
            // The next employee to ask for work may be a new hire. Prepare
            // recovery only at workplaces with an offer, before Decide runs.
            foreach (var workplace in _offers.Keys)
                foreach (var worker in workplace.AssignedWorkers)
                    worker.GetComponent<BorrowedDutyExecutor>()?.PrepareWaterOffer(workplace);
        }
        catch (Exception failure)
        {
            _failed = true;
            _offers.Clear();
            foreach (var (actor, _) in _active) actor.RequestCancel();
            foreach (var bell in bells) if (bell) bell.Standby = BellStandby.Error;
            Debug.LogError($"wildfire_firebell_mobilization_failed error={failure}");
        }
    }

    // Rotate at most one unanswered call per bell after the field advances.
    // Keep the others available while Timberborn finishes the workers' jobs.
    private void PassUnansweredCall(FireBellStation bell)
    {
        long revision = _field.Revision;
        if (bell.LastRotation == revision) return;
        int pending = PendingCount(bell);
        if (pending == 0 || !_field.Ready || !bell.HasKeeper) return;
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
        bell.FirstWorkplace = Array.IndexOf(Roster.Workplaces.Snapshot, oldest.Donor) + 1;
        oldest.Donor.StartAfter(oldest.Actor);
    }

    internal BrigadeReport Observe(FireBellStation bell) => Crew.Observe(bell);

    public string Describe(FireBellStation bell, ILoc loc) => BrigadePanel.Describe(Observe(bell), loc);

    private BellStandby Prepare(FireBellStation bell)
    {
        if (!_field.Ready || _resources.IsIndeterminate) return BellStandby.Unavailable;
        if (bell.KeeperIssue is { } issue) return issue;
        if (bell.Access.Accesses.Count == 0) return BellStandby.NoEntrance;
        // The keeper stays at the bell. Check coverage even with a full crew,
        // then check paths from each volunteer’s actual departure point.
        var anchor = bell.Access.Accesses[0];
        if (!_targets.TryFindFireInRange(anchor, FireBellStation.ResponseRange, out var alarmCell))
            return BrigadeStorage.HasStorageForTrip(bell) ? BellStandby.Watching : BellStandby.StorageFull;
        bell.AlarmCell = alarmCell;
        int active = _active.CountAt(bell);
        if (active >= FireBellStation.BrigadeLimit) return BellStandby.NoVolunteer;
        return bell.Staffing.Shortage ?? Recruit(bell, anchor, active);
    }

    private bool TryOfferShore(FireBellStation bell, Volunteer volunteer, ref BellStandby standby)
    {
        var (donor, actor, origin, target) = volunteer;
        var storage = actor.FindReturnInventory(origin, bell);
        if (storage is null)
        {
            if (standby != BellStandby.NoShore) standby = BellStandby.NoStorage;
            return false;
        }
        var routes = bell.Routes(actor.EntityId, target, tank: false);
        var banks = _shore.Candidates(origin, FireBellStation.ResponseRange, PendingShoreDraws()) ?? Array.Empty<(Vector3Int, Vector3)>();
        foreach (var candidate in routes.Plan(_field, origin, target, banks, _sources.CanUseBank))
        {
            if (!_sources.TryGetOrCreate(candidate.Input, candidate.Pickup, out var source)) continue;
            var pickup = new ShorePickup(source, candidate.Pickup);
            var trip = new BorrowedWaterTrip(_sources, pickup, target.CellIndex, candidate.Approach,
                storage, () => Authorized(bell, donor)) { Bell = bell };
            _offers.Add(donor.Workplace, new Offer(bell, donor, actor, origin, trip, _field.Revision));
            return true;
        }
        if (routes.Obstruction is { } blocked)
        {
            bell.Obstruction = blocked;
            standby = BellStandby.NoApproach;
        }
        else standby = BellStandby.NoShore;
        return false;
    }

    // Planning uses a fixed bell origin. Each actual trip starts at its
    // volunteer and still needs a safe journey there, to the fire and back.
    internal IEnumerable<Vector3> WaterAccess(FireBellStation bell, Vector3 center, HashSet<Guid>? targets = null)
    {
        if (_failed || !_field.Ready) yield break;
        const int range = FireBellStation.ResponseRange;
        var banks = _shore.Candidates(center, range, PendingShoreDraws());
        if (banks != null)
            foreach (var (input, bank) in banks)
                if (_field.SafePosition(bank) && _sources.CanUseBank(input, bank)) yield return bank;

        if (!bell.AllowTankWater || bell.GetComponent<DistrictBuilding>()?.District is not { } district) yield break;
        var pending = PendingTankDraws();
        var registry = district.GetComponent<DistrictInventoryRegistry>();
        foreach (var tank in registry.ActiveInventoriesWithStock(WardenEquipment.WaterId))
        {
            if (targets?.Contains(tank.GetComponent<EntityComponent>().EntityId) == true) continue;
            pending.TryGetValue(tank, out int ahead);
            if (!BrigadeStorage.HasSpareWater(tank, ahead) ||
                !BrigadeStorage.OpenInDistrict(tank, district)) continue;
            foreach (var access in BrigadeStorage.Entrances(tank))
                if ((access - center).sqrMagnitude <= range * range && _field.SafePosition(access)) yield return access;
        }
    }

    internal BankSurvey? SurveyBank(FireBellStation bell)
    {
        if (_failed || !_field.Ready || bell.Access.Accesses.Count == 0) return null;
        var center = bell.Access.Accesses[0];
        var candidates = _shore.Candidates(center, FireBellStation.ResponseRange, PendingShoreDraws());
        return candidates is null ? null : NaturalWaterSourceShore.Nearest(center, candidates,
            _field.SafePosition, _sources.CanUseBank);
    }

    // Banks sharing a water column compete for the same physical supply.
    private Dictionary<Vector3Int, int> PendingShoreDraws() =>
        PendingDraws(static (ShorePickup pickup) => pickup.Source.Coordinate);

    private Dictionary<Inventory, int> PendingTankDraws() =>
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

    internal void HoldPlace(BorrowedDutyExecutor actor, FireBellStation bell) => _active.TryRejoin(actor, bell);

    // Rejoin the original bell and, for an empty bucket, the same physical intake.
    internal BorrowedWaterTrip? ResumeDelivery(BorrowedDutyExecutor actor, FireBrigadeWorkplace donor,
        SavedWaterTrip saved, Inventory storage)
    {
        var bell = saved.Bell;
        if (!_active.CanRejoin(actor, bell)) return null;
        // The save may fall between a teammate's throw and our worker tick.
        // Validate the saved geometry here. As in uninterrupted play, TickWater
        // must recheck the target and CanApply must verify it before spending.
        if (_failed || !Authorized(bell, donor) || bell.Access.Accesses.Count == 0 ||
            !_targets.TryCenter(saved.Cell, out var center) ||
            !WardenTargetSelector.InReach(center, saved.Approach) || !_field.ClearDrop(center, saved.Approach) ||
            (center - bell.Access.Accesses[0]).sqrMagnitude > FireBellStation.ResponseRange * FireBellStation.ResponseRange)
            return null;
        if (saved.Pickup is ShorePickup intake && !_sources.IsUsable(intake.Source, intake.Point)) return null;
        if (!_active.TryRejoin(actor, bell)) return null;
        return new BorrowedWaterTrip(_sources, saved.Pickup, saved.Cell, saved.Approach, storage,
            () => Authorized(bell, donor)) { Bell = bell, Rerouted = saved.Rerouted };
    }

    // Reviews and alarms need current consent, even while the clock is
    // paused between the panel's refreshes. Availability is checked at dispatch.
    private IEnumerable<FireBrigadeWorkplace> Participants(FireBellStation bell)
    {
        var district = bell.GetComponent<DistrictBuilding>()?.District;
        if (district is null) yield break;
        foreach (var donor in Roster.Workplaces.Snapshot)
            if (donor && donor.Volunteers && ReferenceEquals(donor.GetComponent<DistrictBuilding>()?.District, district))
                yield return donor;
    }

    private bool Authorized(FireBellStation bell, FireBrigadeWorkplace donor) =>
        _field.Ready && !_resources.IsIndeterminate && bell && donor && donor.Supported && donor.Volunteers &&
        bell.HasKeeper && ResponseWorkplace.Available(donor.Workplace) &&
        bell.GetComponent<DistrictBuilding>()?.District is { } district &&
        ReferenceEquals(donor.GetComponent<DistrictBuilding>()?.District, district);

    private int PendingCount(FireBellStation bell)
    {
        int count = 0;
        foreach (var offer in _offers.Values)
            if (ReferenceEquals(offer.Bell, bell)) count++;
        return count;
    }

    private static bool InRange(FireBellStation bell, Vector3 origin) => bell.Access.Accesses.Count > 0 &&
        (origin - bell.Access.Accesses[0]).sqrMagnitude <= FireBellStation.ResponseRange * FireBellStation.ResponseRange;

    private bool OfferUsable(Offer offer) => Authorized(offer.Bell, offer.Donor) && offer.Actor &&
        InRange(offer.Bell, offer.Actor.ResponseOrigin) && offer.Actor.WaterOfferUsable(offer.Donor.Workplace, offer.Trip);

    internal bool TryRedirect(FireBellStation bell, Vector3 origin, Vector3 from, out WardenTarget target)
    {
        target = default;
        return !_failed && bell.Access.Accesses.Count > 0 &&
            _targets.TryRedirect(from, bell.Access.Accesses[0], origin, FireBellStation.ResponseRange, out target);
    }

    internal bool IsArmedAt(Workplace workplace) => OpenOffer(workplace) is not null;

    private Offer? OpenOffer(Workplace workplace)
    {
        if (!_offers.TryGetValue(workplace, out var offer) || !Authorized(offer.Bell, offer.Donor)) return null;
        if (offer.Trip.FromTank && !offer.Bell.AllowTankWater) return null;
        return _active.CountAt(offer.Bell) < FireBellStation.BrigadeLimit ? offer : null;
    }

    internal bool TryOffer(Workplace workplace, BorrowedDutyExecutor actor)
    {
        if (!actor || OpenOffer(workplace) is not { } offer || _active.Contains(actor)) return false;
        if (offer.TripFor(actor) is not { } trip || !_active.TryLaunch(actor, offer.Bell, workplace, trip)) return false;
        _offers.Remove(workplace);
        offer.Bell.ClearSearch(actor.EntityId);
        return true;
    }

    private sealed record Offer(FireBellStation Bell, FireBrigadeWorkplace Donor, BorrowedDutyExecutor Actor,
        Vector3 Origin, BorrowedWaterTrip Trip, long Revision)
    {
        // A coworker setting out from a different place needs a fresh
        // return route. Only a new survey can authorize tank use there.
        internal BorrowedWaterTrip? TripFor(BorrowedDutyExecutor worker)
        {
            var from = worker.ResponseOrigin;
            if (!InRange(Bell, from)) return null;
            if (ReferenceEquals(Actor, worker) || from.Equals(Origin)) return Trip;
            if (Trip.FromTank || !worker.CanReceiveWaterOffer(Donor.Workplace) ||
                worker.FindReturnInventory(from, Bell) is not { } storage) return null;
            return Trip with { ReturnInventory = storage };
        }
    }
}
