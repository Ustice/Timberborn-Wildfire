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
    private readonly FireSafetyField _field;
    private readonly WardenTargetSelector _targets;
    private readonly NaturalWaterSourceFactory _sources;
    private readonly NaturalWaterSourceShore _shore;
    private readonly NativeResourceCoordinator _resources;
    private readonly Dictionary<Workplace, Offer> _offers = new();
    private readonly Dictionary<BorrowedDutyExecutor, FireBellStation> _active = new();
    private readonly List<BorrowedDutyExecutor> _departed = new();
    private float _nextRefresh;
    private bool _failed;

    internal FireBellMobilization(FireBellRoster roster, FireSafetyField field, WardenTargetSelector targets,
        NaturalWaterSourceFactory sources, NaturalWaterSourceShore shore, NativeResourceCoordinator resources)
    { Roster = roster; _field = field; _targets = targets; _sources = sources; _shore = shore; _resources = resources; }

    public void Unload()
    {
        _offers.Clear();
        _active.Clear();
        _departed.Clear();
        Roster.Bells.Clear();
        Roster.Workplaces.Clear();
        _failed = false;
        _nextRefresh = 0;
    }

    public void UpdateSingleton()
    {
        // RequestCancel only marks the trip. Defer removals so a running
        // brigade needs no new snapshot on each rendered frame.
        foreach (var (actor, station) in _active)
        {
            if (!actor || actor.Phase == BorrowedDutyPhase.Idle) _departed.Add(actor);
            else if (actor.Rejoining)
            {
                if (!actor.NativeExecutionOwned) _departed.Add(actor);
            }
            else if (!station || !station.HasKeeper || !_field.Ready) actor.RequestCancel();
        }
        foreach (var actor in _departed) _active.Remove(actor);
        _departed.Clear();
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
            foreach (var actor in _active.Keys) actor.RequestCancel();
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

    public string Describe(FireBellStation bell, ILoc loc) => Describe(Observe(bell), loc);

    // A pending offer is not a worker. Resolve again on click because the
    // previous runner can finish or leave the crew between panel updates.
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
            if (priority == BucketDuty.Deliver) break;
        }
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

    // A selected bell gathers pins in the same pass as the trip report.
    // Other callers need no equipment check for a pin.
    internal BrigadeReport Observe(FireBellStation bell,
        List<(BorrowedDutyExecutor Actor, BucketDuty Duty)>? pins = null)
    {
        pins?.Clear();
        var activity = new BrigadeActivity();
        bool fetchingTank = false;
        BlockedThrow? turnback = null;
        foreach (var pair in _active)
        {
            var actor = pair.Key;
            if (!ReferenceEquals(pair.Value, bell) || !actor) continue;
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
        return new(activity, standby, PendingCount(bell), burning)
        {
            KeeperObstruction = standby == BellStandby.AwaitingKeeper ? bell.GetComponent<KeeperEntry>().Obstruction : null,
            FetchingTank = fetchingTank,
            Turnback = turnback,
            Incoming = pins is null ? 0 : IncomingBuckets(bell, pins).Count
        };
    }

    internal static string Describe(BrigadeReport report, ILoc loc)
    {
        var activity = report.Crew;
        var key = activity.Message(report.Standby, report.Pending, report.Burning);
        if (report.FetchingTank && key == "Wildfire.FireBell.Fetching") return loc.T("Wildfire.FireBell.FetchingTank");
        return key switch
        {
            "Wildfire.FireBell.Crew" or "Wildfire.FireBell.CrewWithWater" => BrigadePanel.DescribeCrew(activity, loc),
            "Wildfire.FireBell.OutOfRange" => loc.T(key, FireBellStation.ResponseRange),
            "Wildfire.FireBell.AllReturning" => loc.T(key, activity.Returning),
            "Wildfire.FireBell.AllReturningWithWater" when activity.WithWater == activity.Returning =>
                loc.T("Wildfire.FireBell.AllCarrying", activity.Returning),
            "Wildfire.FireBell.AllReturningWithWater" => loc.T(key, activity.Returning, activity.WithWater),
            _ => loc.T(key)
        };
    }

    private BellStandby Prepare(FireBellStation bell)
    {
        if (!_field.Ready || _resources.IsIndeterminate) return BellStandby.Unavailable;
        if (bell.KeeperIssue is { } issue) return issue;
        if (bell.Access.Accesses.Count == 0) return BellStandby.NoEntrance;
        // The keeper stays at the bell. Check coverage even with a full crew,
        // then check paths from each volunteer’s actual departure point.
        var anchor = bell.Access.Accesses[0];
        if (!_targets.TryFindFireInRange(anchor, FireBellStation.ResponseRange, out var alarmCell))
            return HasBucketStorage(bell) ? BellStandby.Watching : BellStandby.StorageFull;
        bell.AlarmCell = alarmCell;
        int active = ActiveCount(bell);
        if (active >= FireBellStation.BrigadeLimit) return BellStandby.NoVolunteer;
        var standby = BellStandby.NoVolunteer;
        if (bell.Staffing.Shortage is { } shortage) return shortage;
        List<Volunteer>? waiting = null;
        bool considerTanks = bell.AllowTankWater && active == 0 && PendingCount(bell) == 0;
        bool OfferShore(Volunteer volunteer)
        {
            if (PrepareTrip(bell, volunteer, ref standby)) return true;
            if (considerTanks) (waiting ??= new()).Add(volunteer);
            return false;
        }

        bool distant = false, nearby = false;
        Volunteer? blocked = null;
        int count = 0;
        var donors = Roster.Workplaces.Snapshot;
        for (int offset = 0; offset < donors.Length; offset++)
        {
            if (active + PendingCount(bell) >= FireBellStation.BrigadeLimit) break;
            var donor = donors[(bell.FirstWorkplace + offset) % donors.Length];
            if (!Authorized(bell, donor)) continue;
            if (_offers.ContainsKey(donor.Workplace)) continue;
            var employees = donor.Workplace.AssignedWorkers.ToArray();
            for (int i = 0; i < employees.Length; i++)
            {
                var worker = employees[(donor.FirstEmployee + i) % employees.Length];
                var actor = worker.GetComponent<BorrowedDutyExecutor>();
                if (actor is null || _active.ContainsKey(actor) || !actor.CanReceiveWaterOffer(donor.Workplace)) continue;
                var origin = actor.ResponseOrigin;
                if (!InRange(bell, origin))
                {
                    distant = true;
                    continue;
                }
                nearby = true;
                var aim = _targets.FindVolunteerAim(origin, anchor, FireBellStation.ResponseRange,
                    bell.TargetSearch(actor.EntityId));
                if (aim is not { } target)
                {
                    if (standby == BellStandby.NoVolunteer) standby = BellStandby.NoApproach;
                    continue;
                }
                var volunteer = new Volunteer(donor, actor, origin, target);
                if (target.Obstruction is { } hit)
                {
                    bell.Obstruction ??= hit;
                    if (count == 0 || count == bell.NextBlockedVolunteer) blocked = volunteer;
                    count++;
                    if (standby == BellStandby.NoVolunteer) standby = BellStandby.NoApproach;
                    continue;
                }
                if (OfferShore(volunteer)) break;
            }
        }
        if (distant && !nearby && active == 0 && PendingCount(bell) == 0) return BellStandby.OutOfRange;
        // Spend at most one extra shoreline survey per bell per refresh.
        // Rotate so one unreachable workplace cannot starve the others.
        if (blocked is { } backup && active + PendingCount(bell) < FireBellStation.BrigadeLimit)
        {
            int index = bell.NextBlockedVolunteer < count ? bell.NextBlockedVolunteer : 0;
            bell.NextBlockedVolunteer = (index + 1) % count;
            if (backup.Actor && Authorized(bell, backup.Donor) && !_offers.ContainsKey(backup.Donor.Workplace) &&
                backup.Actor.CanReceiveWaterOffer(backup.Donor.Workplace) && backup.Actor.ResponseOrigin == backup.Origin)
                OfferShore(backup);
        }
        if (waiting is not null && PendingCount(bell) == 0)
            standby = TryOfferBackup(bell, waiting);
        // A shore-only search while a volunteer is out says nothing about
        // tank backup once they return. Never present that partial result as
        // a district-wide storage or routing problem between surveys.
        return active > 0 && bell.AllowTankWater ? BellStandby.Rechecking : standby;
    }

    private readonly record struct Volunteer(FireBrigadeWorkplace Donor, BorrowedDutyExecutor Actor,
        Vector3 Origin, VolunteerAim Target);

    private bool PrepareTrip(FireBellStation bell, Volunteer volunteer, ref BellStandby standby)
    {
        var (donor, actor, origin, target) = volunteer;
        var storage = actor.FindReturnInventory(origin, bell);
        if (storage is null)
        {
            if (standby != BellStandby.NoShore) standby = BellStandby.NoStorage;
            return false;
        }
        var routes = bell.Routes(actor.EntityId, target, tank: false);
        var banks = _shore.Candidates(origin, FireBellStation.ResponseRange, PendingPickups()) ?? Array.Empty<(Vector3Int, Vector3)>();
        foreach (var candidate in routes.Plan(_field, origin, target, banks, _sources.CanUseBank))
        {
            if (!_sources.TryGetOrCreate(candidate.Input, candidate.Pickup, out var source)) continue;
            var trip = new BorrowedWaterTrip(_sources, source, candidate.Pickup, target.CellIndex, candidate.Approach,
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
        var banks = _shore.Candidates(center, range, PendingPickups());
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
            if (!BorrowedDutyExecutor.HasSpareWater(tank, ahead) ||
                !BorrowedDutyExecutor.OpenInDistrict(tank, district)) continue;
            foreach (var access in BorrowedDutyExecutor.ReturnAccesses(tank))
                if ((access - center).sqrMagnitude <= range * range && _field.SafePosition(access)) yield return access;
        }
    }

    internal BankSurvey? SurveyBank(FireBellStation bell)
    {
        if (_failed || !_field.Ready || bell.Access.Accesses.Count == 0) return null;
        var center = bell.Access.Accesses[0];
        var candidates = _shore.Candidates(center, FireBellStation.ResponseRange, PendingPickups());
        return candidates is null ? null : NaturalWaterSourceShore.Nearest(center, candidates,
            _field.SafePosition, _sources.CanUseBank);
    }

    // Count a shared intake once per empty bucket, across all bells and banks.
    // Rebuild for each offer so a cancellation or fill frees capacity immediately.
    // This is a routing estimate only. The native credit check still owns pickup.
    private Dictionary<Vector3Int, int> PendingPickups()
    {
        var counts = new Dictionary<Vector3Int, int>();
        void Expect(Vector3Int cell)
        {
            counts.TryGetValue(cell, out int count);
            counts[cell] = count + 1;
        }
        foreach (var offer in _offers.Values)
            if (offer.Trip.Source is { } source) Expect(source.Coordinate);
        foreach (var actor in _active.Keys)
            if (actor && actor.PendingIntake is { } cell) Expect(cell);
        return counts;
    }

    internal void HoldPlace(BorrowedDutyExecutor actor, FireBellStation bell)
    {
        if (ActiveCount(bell) < FireBellStation.BrigadeLimit) _active.TryAdd(actor, bell);
    }

    // Rejoin the original bell and, for an empty bucket, the same physical intake.
    internal BorrowedWaterTrip? ResumeDelivery(BorrowedDutyExecutor actor, FireBrigadeWorkplace donor,
        SavedWaterTrip saved, global::Timberborn.InventorySystem.Inventory storage)
    {
        var bell = saved.Bell;
        if (_active.TryGetValue(actor, out var prior)
            ? !ReferenceEquals(prior, bell)
            : ActiveCount(bell) >= FireBellStation.BrigadeLimit) return null;
        // The save may fall between a teammate's throw and our worker tick.
        // Validate the saved geometry here. As in uninterrupted play, TickWater
        // must recheck the target and CanApply must verify it before spending.
        if (_failed || !Authorized(bell, donor) || bell.Access.Accesses.Count == 0 ||
            !_targets.TryCenter(saved.Cell, out var center) ||
            !WardenTargetSelector.InReach(center, saved.Approach) || !_field.ClearDrop(center, saved.Approach) ||
            (center - bell.Access.Accesses[0]).sqrMagnitude > FireBellStation.ResponseRange * FireBellStation.ResponseRange)
            return null;
        var intake = saved.Pickup as SavedIntake;
        if (intake is not null && !_sources.IsUsable(intake.Source, intake.Point)) return null;
        _active[actor] = bell;
        return new BorrowedWaterTrip(_sources, intake?.Source, saved.Pickup?.Point ?? default, saved.Cell, saved.Approach, storage,
            () => Authorized(bell, donor)) { Bell = bell, FromTank = saved.Pickup is SavedTank, Rerouted = saved.Rerouted };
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

    private int ActiveCount(FireBellStation bell) => _active.Count(pair => ReferenceEquals(pair.Value, bell));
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

    internal bool IsArmedAt(Workplace workplace) => _offers.TryGetValue(workplace, out var offer) &&
        Authorized(offer.Bell, offer.Donor) && (!offer.Trip.FromTank || offer.Bell.AllowTankWater) &&
        ActiveCount(offer.Bell) < FireBellStation.BrigadeLimit;

    internal bool TryOffer(Workplace workplace, BorrowedDutyExecutor actor)
    {
        if (!actor || !IsArmedAt(workplace) || _active.ContainsKey(actor)) return false;
        var offer = _offers[workplace];
        var origin = actor.ResponseOrigin;
        if (!InRange(offer.Bell, origin)) return false;
        var trip = offer.Trip;
        if (!ReferenceEquals(offer.Actor, actor) && !origin.Equals(offer.Origin))
        {
            // A different start can change the return route and whether a
            // shore trip is possible. Never extend tank permission to it.
            if (trip.FromTank || !actor.CanReceiveWaterOffer(workplace) ||
                actor.FindReturnInventory(origin, offer.Bell) is not { } storage) return false;
            trip = trip with { ReturnInventory = storage };
        }
        // TryLaunchWater checks the actual employee, both walks, equipment,
        // return storage, the live target and water before binding the job.
        _active.Add(actor, offer.Bell);
        bool launched = false;
        try { launched = actor.TryLaunchWater(workplace, trip); }
        finally { if (!launched) _active.Remove(actor); }
        if (!launched) return false;
        _offers.Remove(workplace);
        offer.Bell.ClearSearch(actor.EntityId);
        return true;
    }

    private sealed record Offer(FireBellStation Bell, FireBrigadeWorkplace Donor, BorrowedDutyExecutor Actor,
        Vector3 Origin, BorrowedWaterTrip Trip, long Revision);
}
