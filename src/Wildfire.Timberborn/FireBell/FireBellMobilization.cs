using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.SingletonSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Normal bell offers; native workplace arbitration decides when an employee can accept.</summary>
public sealed class FireBellMobilization : IUpdatableSingleton, IUnloadableSingleton
{
    private readonly EntityRegistry _entities;
    private readonly FireSafetyField _field;
    private readonly WardenTargetSelector _targets;
    private readonly NaturalWaterSourceFactory _sources;
    private readonly NaturalWaterSourceShore _shore;
    private readonly NativeResourceCoordinator _resources;
    private readonly Dictionary<Workplace, Offer> _offers = new();
    private readonly Dictionary<BorrowedDutyExecutor, FireBellStation> _active = new();
    private float _nextRefresh;
    private bool _failed;

    internal FireBellMobilization(EntityRegistry entities, FireSafetyField field, WardenTargetSelector targets,
        NaturalWaterSourceFactory sources, NaturalWaterSourceShore shore, NativeResourceCoordinator resources)
    { _entities = entities; _field = field; _targets = targets; _sources = sources; _shore = shore; _resources = resources; }

    public void Unload() { _offers.Clear(); _active.Clear(); _failed = false; _nextRefresh = 0; }

    public void UpdateSingleton()
    {
        foreach (var pair in _active.ToArray())
        {
            if (!pair.Key || pair.Key.Phase == BorrowedDutyPhase.Idle) { _active.Remove(pair.Key); continue; }
            if (!pair.Value || !pair.Value.HasKeeper || !_field.Ready) pair.Key.RequestCancel();
        }
        if (_failed || Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + .5f;
        var bells = _entities.Entities.Select(entity => entity.GetComponent<FireBellStation>())
            .Where(bell => bell is not null && bell).ToArray();
        try
        {
            foreach (var pair in _offers.ToArray())
                if (!OfferUsable(pair.Value)) _offers.Remove(pair.Key);
            foreach (var bell in bells) Prepare(bell!);
        }
        catch (Exception failure)
        {
            _failed = true;
            _offers.Clear();
            foreach (var actor in _active.Keys) actor.RequestCancel();
            foreach (var bell in bells) bell!.ResponseStatus = "Response unavailable; see Wildfire log";
            Debug.LogError($"wildfire_firebell_mobilization_failed error={failure}");
        }
    }

    private void Prepare(FireBellStation bell)
    {
        if (!_field.Ready || _resources.IsIndeterminate) { bell.ResponseStatus = "Fire response unavailable"; return; }
        if (!bell.HasKeeper || bell.Access.Accesses.Count == 0) { bell.ResponseStatus = "Waiting for keeper at bell"; return; }
        int active = ActiveCount(bell);
        if (active >= FireBellStation.BrigadeLimit) { bell.ResponseStatus = $"Responding: {active}/{FireBellStation.BrigadeLimit}"; return; }
        var anchor = bell.Access.Accesses[0];
        if (!_targets.TryFindTargetInRange(anchor, anchor, FireBellStation.ResponseRange, out _))
        { bell.ResponseStatus = "Watching: no safely reachable fire"; return; }
        bell.ResponseStatus = active > 0 ? $"Responding: {active}/{FireBellStation.BrigadeLimit}" : "Waiting for volunteering workers";
        var donors = _entities.Entities.Select(entity => entity.GetComponent<FireBrigadeWorkplace>())
            .Where(donor => donor is not null && Authorized(bell, donor)).ToArray();
        foreach (var donor in donors)
        {
            if (active + PendingCount(bell) >= FireBellStation.BrigadeLimit) break;
            if (_offers.ContainsKey(donor!.Workplace)) continue;
            foreach (var worker in donor.Workplace.AssignedWorkers.ToArray())
            {
                var actor = worker.GetComponent<BorrowedDutyExecutor>();
                if (actor is null || _active.ContainsKey(actor) || !actor.PrepareWaterOffer(donor.Workplace)) continue;
                var origin = actor.ResponseOrigin;
                if ((origin - anchor).sqrMagnitude > FireBellStation.ResponseRange * FireBellStation.ResponseRange) continue;
                if (!_targets.TryFindTargetInRange(origin, anchor, FireBellStation.ResponseRange, out var target)) continue;
                var storage = actor.FindReturnInventory(origin);
                if (storage is null) { bell.ResponseStatus = "No reachable space to return unused water"; continue; }
                foreach (var candidate in _shore.Candidates(origin, FireBellStation.ResponseRange))
                {
                    if (!_field.SafeRoute(origin, candidate.Shore) || !_field.SafeRoute(candidate.Shore, target.Approach)) continue;
                    if (!_sources.TryGetOrCreate(candidate.Input, candidate.Shore, out var source)) continue;
                    var trip = new BorrowedWaterTrip(_sources, source, candidate.Shore, target.CellIndex, target.Approach,
                        storage, () => Authorized(bell, donor));
                    _offers.Add(donor.Workplace, new Offer(bell, donor, actor, trip));
                    bell.ResponseStatus = $"Mobilizing volunteers: {active}/{FireBellStation.BrigadeLimit}";
                    break;
                }
                if (_offers.ContainsKey(donor.Workplace)) break;
                bell.ResponseStatus = "No clean reachable shore; drinking water protected";
            }
        }
        if (PendingCount(bell) > 0)
            bell.ResponseStatus = $"Mobilizing volunteers: {active}/{FireBellStation.BrigadeLimit}";
    }

    private bool Authorized(FireBellStation bell, FireBrigadeWorkplace donor) =>
        _field.Ready && !_resources.IsIndeterminate && bell && bell.HasKeeper && donor && donor.Supported && donor.Volunteers &&
        donor.Workplace.Enabled && bell.GetComponent<DistrictBuilding>()?.District is { } district &&
        ReferenceEquals(donor.GetComponent<DistrictBuilding>()?.District, district);

    private int ActiveCount(FireBellStation bell) => _active.Count(pair => ReferenceEquals(pair.Value, bell));
    private int PendingCount(FireBellStation bell) => _offers.Values.Count(offer => ReferenceEquals(offer.Bell, bell));

    private bool OfferUsable(Offer offer) => Authorized(offer.Bell, offer.Donor) && offer.Actor &&
        offer.Bell.Access.Accesses.Count > 0 &&
        (offer.Actor.ResponseOrigin - offer.Bell.Access.Accesses[0]).sqrMagnitude <= FireBellStation.ResponseRange * FireBellStation.ResponseRange &&
        offer.Actor.WaterOfferUsable(offer.Donor.Workplace, offer.Trip);

    internal bool IsArmedAt(Workplace workplace) => _offers.TryGetValue(workplace, out var offer) &&
        Authorized(offer.Bell, offer.Donor) && ActiveCount(offer.Bell) < FireBellStation.BrigadeLimit;

    internal bool TryOffer(Workplace workplace, BorrowedDutyExecutor actor)
    {
        if (!IsArmedAt(workplace) || _active.ContainsKey(actor)) return false;
        var offer = _offers[workplace];
        if (!ReferenceEquals(offer.Actor, actor) || !OfferUsable(offer)) return false;
        _active.Add(actor, offer.Bell);
        bool launched = false;
        try { launched = actor.TryLaunchWater(workplace, offer.Trip); }
        finally { if (!launched) _active.Remove(actor); }
        if (!launched) return false;
        _offers.Remove(workplace);
        offer.Bell.ResponseStatus = $"Responding: {ActiveCount(offer.Bell)}/{FireBellStation.BrigadeLimit}";
        return true;
    }

    private sealed record Offer(FireBellStation Bell, FireBrigadeWorkplace Donor, BorrowedDutyExecutor Actor, BorrowedWaterTrip Trip);
}
