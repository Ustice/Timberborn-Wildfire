using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.Resources;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.CharacterNavigation;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.Persistence;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireResponse;

/// <summary>A registered native executor owns one sortie, including its pending application after reload.</summary>
public sealed class WardenExecutor : BaseComponent, IExecutor, IAwakableComponent, IPostInitializableEntity, IDeletableEntity,
    INativeWaterApplicationProducer
{
    private static readonly ComponentKey Key = new("Wildfire.WardenExecutor");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<float> HoursKey = new("Hours");
    private static readonly PropertyKey<WardenStation> StationKey = new("Station");
    private static readonly PropertyKey<int> CellKey = new("Cell");
    private static readonly PropertyKey<Vector3> ApproachKey = new("Approach");
    private static readonly PropertyKey<Vector3> DestinationKey = new("Destination");
    private readonly FireSafetyField _field;
    private readonly WardenTargetSelector _targets;
    private readonly NativeResourceCoordinator _delivery;
    private readonly ReferenceSerializer _references;
    private readonly INavigationService _navigation;
    private readonly WardenSortie _sortie = new();
    private WardenApproaches? _failedApproaches;
    private BehaviorManager _behaviorManager = null!;
    private TimberbornFireWalk _movement = null!;
    private Navigator _navigator = null!;
    private WardenEquipment _equipment = null!;
    private BorrowedDutyBehavior _returnBehavior = null!;
    private GoodReserver _reserver = null!;
    private GoodCarrier _carrier = null!;
    private Worker _worker = null!;
    private NeedManager _needs = null!;
    private Mortal _mortal = null!;
    private WardenStation? _station;
    private WardenTarget _target;
    private Vector3 _destination;
    private DeliveryRoute _approach;
    private bool _restoreWalk;
    private Guid _entityId;
    public WardenPhase Phase => _sortie.Phase;
    // Only this trip's successful inventory commit can launch a visual stream.
    // A saved return has no pending water application to replay.
    internal Vector3? AppliedAt { get; private set; }
    internal Vector3? AimPoint => Phase is WardenPhase.Applying or WardenPhase.AwaitingApplication &&
        _equipment.Loaded && _targets.TryCenter(_target.CellIndex, out var point) ? point : null;
    public WardenResponseReason ResponseReason { get; private set; }
    private string _status = "Ready";
    public string Status
    {
        get => _status;
        private set
        {
            if (_status == value) return;
            _status = value;
            Debug.Log($"wildfire_warden beaver={_entityId} phase={_sortie.Phase} cell={_target.CellIndex} status=\"{value}\"");
        }
    }

    public WardenExecutor(FireSafetyField field, WardenTargetSelector targets, NativeResourceCoordinator delivery,
        ReferenceSerializer references, INavigationService navigation)
    { _field = field; _targets = targets; _delivery = delivery; _references = references; _navigation = navigation; }

    public void Awake()
    {
        _entityId = GetComponent<EntityComponent>().EntityId;
        _behaviorManager = GetComponent<BehaviorManager>();
        _movement = TimberbornFireWalk.Create(this, _field, () => _sortie.Phase switch
        {
            WardenPhase.Fetching or WardenPhase.Approaching => FireWalkMode.Outbound,
            WardenPhase.Returning => FireWalkMode.Escape,
            _ => FireWalkMode.Ignore
        });
        _navigator = GetComponent<Navigator>();
        _equipment = GetComponent<WardenEquipment>();
        _returnBehavior = GetComponent<BorrowedDutyBehavior>();
        _reserver = GetComponent<GoodReserver>();
        _carrier = GetComponent<GoodCarrier>();
        _worker = GetComponent<Worker>();
        _needs = GetComponent<NeedManager>();
        _mortal = GetComponent<Mortal>();
        _delivery.Register(this);
    }

    public void PostInitializeEntity() => OfferUnusedWater();

    private void OfferUnusedWater()
    {
        if (_sortie.Phase != WardenPhase.Idle || !_equipment.Loaded ||
            (_worker.Employed && _worker.Workplace.GetComponent<WardenStation>())) return;
        _returnBehavior.AdoptWardenWater();
    }

    public void DeleteEntity()
    {
        ReleaseReservation();
        _movement.Dispose();
        _delivery.Unregister(this);
    }

    public bool TryLaunch(WardenStation station)
    {
        TimberbornOwnedWalker.Verify();
        if (!_field.Ready || _delivery.IsIndeterminate) return Refuse(WardenResponseReason.Unavailable, "Fire simulation unavailable");
        if (_carrier.IsCarrying || _reserver.StockReservation.Inventory is not null || _reserver.CapacityReservation.Inventory is not null)
            return Refuse(WardenResponseReason.OtherWork, "Finishing previous work");
        if (station.Access.Accesses.Count == 0) return Refuse(WardenResponseReason.NoAccess, "Station has no access");
        var start = _navigator.CurrentAccessOrPosition();
        var reason = _targets.FindTarget(start, station.Access.Accesses[0], WardenTargetSelector.ResponseRange, out _target, _failedApproaches);
        if (reason != WardenResponseReason.None)
            return Refuse(reason, reason.ToString());
        if (!_equipment.Loaded && !station.Inventory.HasUnreservedStock(WardenEquipment.Bucket))
            return Refuse(WardenResponseReason.NoWater, "Waiting for water");
        AppliedAt = null;
        _station = station;
        if (!_equipment.Loaded)
        {
            bool reserved = false;
            _delivery.TransferInventory(() =>
            {
                _reserver.ReserveExactStockAmount(station.Inventory, WardenEquipment.Bucket);
                if (!_reserver.HasReservedStock) { _reserver.UnreserveStock(); return; }
                _sortie.Begin(alreadyLoaded: false);
                reserved = true;
            });
            if (!reserved) return Refuse(WardenResponseReason.NoWater, "Reserved water unavailable");
            if (!TryWalkToStation()) { ReleaseReservation(); _sortie.Finish(); _movement.ReleasePause(); return Refuse(WardenResponseReason.UnsafeRoute, "Water access unsafe"); }
        }
        else
        {
            _sortie.Begin(alreadyLoaded: true);
            if (!LaunchWalk(_target.Approach)) { _sortie.Finish(); _movement.ReleasePause(); return Refuse(WardenResponseReason.UnsafeRoute, "Fire approach unsafe"); }
        }
        // If rehired before a return could start, the new trip now owns the unit.
        if (_equipment.Loaded && _returnBehavior.ReturnAssigned) _returnBehavior.Returned();
        ResponseReason = WardenResponseReason.None;
        Status = "Responding";
        return true;
    }

    public ExecutorStatus Tick(float deltaTimeInHours)
    {
        if (_sortie.Phase == WardenPhase.Idle) return ExecutorStatus.Success;
        if (!_behaviorManager.IsRunningExecutor<WardenExecutor>())
            throw new InvalidOperationException("Active warden does not own BehaviorManager's executor.");
        if (_mortal.Dead || _mortal.ShouldDie)
        { ReleaseReservation(); _movement.Stop(); _sortie.Finish(); return ExecutorStatus.Failure; }
        if (_delivery.IsIndeterminate)
        {
            // Keep the installed path intact, but do not let an unmonitored owned mover keep walking.
            _movement.RejectRoute();
            return ExecutorStatus.Running;
        }
        if (!_field.ObservationAvailable) return Finish(WardenResponseReason.Unavailable, "Fire observations unavailable; water retained");
        if (_sortie.Phase == WardenPhase.Returning && _needs.AnyNeedIsInCriticalState())
            return Finish(WardenResponseReason.Interrupted, "Critical needs; water retained");
        if (!_field.Ready && _sortie.Phase != WardenPhase.Returning) return Retreat(WardenResponseReason.Disabled, "Wildfire disabled");
        if (_sortie.Phase != WardenPhase.Returning &&
            (_station is null || !_station || !_station.Operational || !_station.Enabled ||
             !_worker.Employed || _worker.Workplace != _station.Workplace || _needs.AnyNeedIsInCriticalState()))
            return Retreat(WardenResponseReason.Interrupted, "Response interrupted");
        if (_sortie.Phase is WardenPhase.Fetching or WardenPhase.Approaching &&
            !_field.IsBurning(_target.CellIndex)) return Retreat(WardenResponseReason.TargetGone, "Fire no longer burning");
        if (_needsReturnRoute) { _needsReturnRoute = false; return Retreat(ResponseReason, "Replanning return route"); }
        if (_restoreWalk)
        {
            // Walker.Load or native PostLoad navigation may have restored a destination after Load.
            // Stop coherently now that the world is ready; waiting for a paused mover would never finish.
            _movement.Stop();
            _restoreWalk = false;
            if (_sortie.Phase is WardenPhase.Fetching or WardenPhase.Approaching or WardenPhase.Returning)
                if (!LaunchWalk(_destination)) return Retreat(WardenResponseReason.UnsafeRoute, "Saved route no longer safe");
        }
        _sortie.Advance(deltaTimeInHours);
        if (_sortie.HoursInPhase > 2) return Finish(WardenResponseReason.TimedOut, "Response timed out; water retained");
        if (_sortie.Phase is WardenPhase.Applying or WardenPhase.AwaitingApplication)
        {
            if (!CanSpray(out _)) return Retreat(WardenResponseReason.TargetUnavailable, "Target no longer eligible");
            Status = _sortie.AwaitingApplication ? "Applying water" : "Preparing spray";
            return ExecutorStatus.Running;
        }
        // Regenerate on field changes, then inspect the path Walker actually installed (including its prefix).
        if (!_movement.RefreshIfNeeded()) return RerouteOrRetreat();
        var walkStatus = _movement.Tick(deltaTimeInHours);
        if (walkStatus == ExecutorStatus.Running) return ExecutorStatus.Running;
        bool approaching = _sortie.Phase == WardenPhase.Approaching;
        if (approaching && _approach.Via.HasValue)
        {
            if (walkStatus == ExecutorStatus.Failure || !_field.AtSafeEndpoint(Transform.position, _approach.Current))
                return Retreat(WardenResponseReason.Interrupted, "Did not reach safe waypoint");
            _movement.Stop();
            _approach = _approach.Next();
            if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), _approach.Current))
                return RerouteOrRetreat();
            return _movement.Launch(_approach.Current) ? ExecutorStatus.Running :
                Retreat(WardenResponseReason.UnsafeRoute, "Approach interrupted");
        }
        bool arrived = approaching ? _field.AtSafeEndpoint(Transform.position, _target.Approach) : At(_destination);
        if (walkStatus == ExecutorStatus.Failure || !arrived)
        {
            if (approaching)
            {
                (_failedApproaches ??= new()).Reject(_destination, _field.Revision);
                Debug.Log($"wildfire_warden_approach_interrupted cell={_target.CellIndex} status={walkStatus} " +
                    $"destination={_destination} position={Transform.position} access={_navigator.CurrentAccessOrPosition()}");
            }
            return Retreat(WardenResponseReason.Interrupted, "Route interrupted before arrival");
        }
        if (_sortie.Phase == WardenPhase.Fetching)
        {
            if (_station is null || !_equipment.TryFill(_station.Inventory, _reserver)) return Retreat(WardenResponseReason.NoWater, "Reserved water unavailable");
            _sortie.Filled();
            if (!LaunchWalk(_target.Approach)) return Retreat(WardenResponseReason.UnsafeRoute, "Fire approach became unsafe");
            Status = "Carrying water to fire";
            return ExecutorStatus.Running;
        }
        if (approaching)
        { _sortie.Arrived(arrived); return ExecutorStatus.Running; }
        if (_station is not null && _station && AtStation()) _equipment.TryReturn(_station.Inventory);
        return Finish(_equipment.Loaded ? WardenResponseReason.WaterRetained : WardenResponseReason.Complete, _equipment.Loaded ? "Water retained for next response" : "Response complete");
    }

    // A worker standing on a flag can have a navigation access one tile away.
    // Spray from the worker's position. Keep access coordinates for station visits.
    private bool CanSpray(out Vector3 target)
    {
        var position = Transform.position;
        return _targets.TryCenter(_target.CellIndex, out target) && _equipment.Loaded &&
            _field.AtSafeEndpoint(position, _target.Approach) && WardenTargetSelector.InReach(target, position) &&
            _field.IsBurning(_target.CellIndex);
    }

    bool INativeWaterApplicationProducer.TryPrepareApplication(out FireSimChange input, out Action commit) =>
        TryPrepareApplication(out input, out commit);

    internal bool TryPrepareApplication(out FireSimChange input, out Action commit)
    {
        input = default;
        commit = null!;
        if (!_sortie.AwaitingApplication || !_equipment.Loaded || !_field.Ready ||
            _station is null || !_station || !_station.Operational || !_station.Enabled ||
            !_worker.Employed || _worker.Workplace != _station.Workplace ||
            _mortal.Dead || _mortal.ShouldDie || _needs.AnyNeedIsInCriticalState() ||
            !CanSpray(out var target)) return false;
        input = new FireSimChange(_target.CellIndex, AddWater: 3);
        commit = () =>
        {
            _equipment.ConsumeBucket();
            _sortie.Applied();
            AppliedAt = target;
            ResponseReason = WardenResponseReason.Applied;
            _restoreWalk = true;
            // Return routing happens on the next native character tick, outside the GPU commit callback.
            _destination = _navigator.CurrentAccessOrPosition();
            Status = "Water applied";
            _needsReturnRoute = true;
        };
        return true;
    }

    private bool _needsReturnRoute;
    private ExecutorStatus Retreat(WardenResponseReason responseReason, string reason)
    {
        // Set the phase first: a stopped native walk reports Success, not cancellation.
        _sortie.Cancel();
        ReleaseReservation();
        _movement.Stop();
        var accesses = _station is not null && _station ? _station.Access.Accesses : Enumerable.Empty<Vector3>();
        if (!_field.TryRetreat(_navigator.CurrentAccessOrPosition(), accesses, out var safe))
            return Finish(WardenResponseReason.NoSafeReturn, reason + "; no safe route, water retained");
        _destination = safe;
        _restoreWalk = true; // Replan on the next executor tick after the synchronous native stop.
        ResponseReason = responseReason;
        Status = reason + "; withdrawing";
        return ExecutorStatus.Running;
    }

    private bool TryWalkToStation()
    {
        foreach (var access in _station!.Access.Accesses)
            if (LaunchWalk(access)) return true;
        return false;
    }
    // One new search per changed observation. A bend cannot reset the
    // sortie timeout, spend the load or satisfy arrival at the spray site.
    private ExecutorStatus RerouteOrRetreat()
    {
        if (_sortie.Phase == WardenPhase.Approaching && _equipment.Loaded && _field.Revision != _approach.Revision)
        {
            _movement.Stop();
            if (LaunchWalk(_target.Approach)) return ExecutorStatus.Running;
        }
        return Retreat(WardenResponseReason.UnsafeRoute, "Installed route became unsafe");
    }

    private bool LaunchWalk(Vector3 destination)
    {
        if (_sortie.Phase == WardenPhase.Approaching)
        {
            _destination = _target.Approach;
            return _equipment.Loaded &&
                _field.TryPlanDelivery(_navigator.CurrentAccessOrPosition(), _destination, out _approach) &&
                _movement.Launch(_approach.Current);
        }
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), destination, _sortie.Phase == WardenPhase.Returning)) return false;
        _destination = destination;
        return _movement.Launch(destination);
    }
    private bool At(Vector3 destination) => _navigation.InStoppingProximity(_navigator.CurrentAccessOrPosition(), destination);
    private bool AtStation() => _station is not null && _station.Access.Accesses.Any(At);
    private bool Refuse(WardenResponseReason responseReason, string reason) { ResponseReason = responseReason; Status = reason; return false; }
    private ExecutorStatus Finish(WardenResponseReason responseReason, string reason)
    {
        ReleaseReservation();
        _movement.Stop();
        _sortie.Finish();
        AppliedAt = null;
        _movement.ReleasePause();
        OfferUnusedWater();
        ResponseReason = responseReason;
        Status = reason;
        return ExecutorStatus.Success;
    }
    private void ReleaseReservation()
    {
        // Do not retry uncertain writes during mortality/deletion. A live disabled inventory can
        // still own reserved stock even though HasReservedStock reports false.
        if (_delivery.IsIndeterminate || _station is null || _reserver is null ||
            _reserver.StockReservation.Inventory is null || _reserver.StockReservation.Inventory != _station.Inventory) return;
        _delivery.TransferInventory(_reserver.UnreserveStock);
    }

    public void Save(IEntitySaver saver)
    {
        _delivery.ThrowIfSaveUnsafe();
        var state = saver.GetComponent(Key);
        state.Set(PhaseKey, (int)_sortie.Phase);
        state.Set(HoursKey, _sortie.HoursInPhase);
        if (_station is not null && _station) state.Set(StationKey, _station, _references.Of<WardenStation>());
        state.Set(CellKey, _target.CellIndex);
        state.Set(ApproachKey, _target.Approach);
        state.Set(DestinationKey, _destination);
    }
    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        AppliedAt = null;
        _sortie.Restore(state.Get(PhaseKey), state.Get(HoursKey));
        _restoreWalk = false;
        _needsReturnRoute = false;
        if (_sortie.Phase == WardenPhase.Idle) return; // Never stop or pause somebody else's saved walk.
        if (state.Has(StationKey)) state.GetObsoletable(StationKey, _references.Of<WardenStation>(), out _station);
        _target = new WardenTarget(state.Get(CellKey), state.Get(ApproachKey));
        _destination = state.Get(DestinationKey);
        _restoreWalk = true; // Physical stop is deferred until our first owned tick after world loading.
        _needsReturnRoute = _sortie.Phase == WardenPhase.Returning;
    }
}
