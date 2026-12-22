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
    private WardenApproaches? _approaches;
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
    private DeliveryRoute _route;
    private bool _restoreWalk;
    private Guid _entityId;
    public WardenPhase Phase => _sortie.Phase;

    // The native executor owns the gear. An interrupted trip can leave
    // both an old phase and a full tank on an off-duty worker.
    internal bool WearingGear => _mortal && !_mortal.Dead && !_mortal.ShouldDie &&
        ((Phase != WardenPhase.Idle && _behaviorManager && _behaviorManager.IsRunningExecutor<WardenExecutor>()) ||
         (_returnBehavior && _returnBehavior.WearingTank));

    internal WardenEquipment? WornTank => WearingGear ? _equipment : null;

    internal bool Detouring => _route.Via.HasValue;
    // Only this trip's successful inventory commit can launch a visual stream.
    // A saved return has no pending water application to replay.
    internal Vector3? AppliedAt { get; private set; }
    internal bool AppliedFoam { get; private set; }
    internal uint SprayNumber { get; private set; }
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
        _movement = TimberbornFireWalk.Create(this, _field, CurrentWalkMode);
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
        station.Obstruction = null;
        if (!_field.Ready || _delivery.IsIndeterminate) return Refuse(WardenResponseReason.Unavailable, "Fire simulation unavailable");
        if (!ResponseWorkplace.FreeToWalk(_carrier, _reserver))
            return Refuse(WardenResponseReason.OtherWork, "Finishing previous work");
        if (station.Access.Accesses.Count == 0) return Refuse(WardenResponseReason.NoAccess, "Station has no access");

        // Check the spray route from the point where the tank will be full.
        // BeginRefill checks the separate walk to the station.
        bool loaded = _equipment.Loaded;
        var entrance = station.Access.Accesses[0];
        var start = loaded ? _navigator.CurrentAccessOrPosition() : entrance;
        var dispatch = _targets.FindTarget(start, entrance, _approaches ??= new());
        if (dispatch.Reason != WardenResponseReason.None)
        {
            station.Obstruction = dispatch.Obstruction;
            return Refuse(dispatch.Reason, dispatch.Reason.ToString());
        }

        _target = dispatch.Target;
        if (!loaded && !station.Inventory.HasUnreservedStock(WardenEquipment.Bucket))
            return Refuse(WardenResponseReason.NoWater, "Waiting for water");

        AppliedAt = null;
        _station = station;
        if (loaded)
        {
            _sortie.Begin(alreadyLoaded: true);
            if (!BeginApproach(dispatch.Route)) return CancelLaunch("Fire approach unsafe");
        }
        else if (!BeginRefill(station)) return false;

        // If rehired before a return could start, the new trip now owns the unit.
        if (_equipment.Loaded && _returnBehavior.ReturnAssigned) _returnBehavior.Returned();
        ResponseReason = WardenResponseReason.None;
        Status = "Responding";
        return true;
    }

    private bool BeginRefill(WardenStation station)
    {
        // Save the reservation and the fetching phase together.
        bool reserved = false;
        _delivery.TransferInventory(() =>
        {
            _reserver.ReserveExactStockAmount(station.Inventory, WardenEquipment.Bucket);
            if (!_reserver.HasReservedStock)
            {
                _reserver.UnreserveStock();
                return;
            }
            _sortie.Begin(alreadyLoaded: false);
            reserved = true;
        });
        if (!reserved) return Refuse(WardenResponseReason.NoWater, "Reserved water unavailable");

        foreach (var access in station.Access.Accesses)
            if (LaunchWalk(access)) return true;

        ReleaseReservation();
        return CancelLaunch("Water access unsafe");
    }

    private bool CancelLaunch(string reason)
    {
        _sortie.Finish();
        _movement.ReleasePause();
        return Refuse(WardenResponseReason.UnsafeRoute, reason);
    }

    public ExecutorStatus Tick(float deltaTimeInHours)
    {
        if (_sortie.Phase == WardenPhase.Idle) return ExecutorStatus.Success;
        if (!_behaviorManager.IsRunningExecutor<WardenExecutor>())
            throw new InvalidOperationException("Active warden does not own BehaviorManager's executor.");
        if (_mortal.Dead || _mortal.ShouldDie)
        {
            ReleaseReservation();
            _movement.Stop();
            _sortie.Finish();
            return ExecutorStatus.Failure;
        }
        if (_delivery.IsIndeterminate)
        {
            // Keep the installed path intact, but do not let an unmonitored owned mover keep walking.
            _movement.RejectRoute();
            return ExecutorStatus.Running;
        }
        if (!_field.ObservationAvailable)
            return Finish(WardenResponseReason.Unavailable, "Fire observations unavailable; water retained");
        if (_sortie.Phase == WardenPhase.Returning && _needs.AnyNeedIsInCriticalState())
            return Finish(WardenResponseReason.Interrupted, "Critical needs; water retained");
        if (!_field.Ready && _sortie.Phase != WardenPhase.Returning)
            return Retreat(WardenResponseReason.Disabled, "Wildfire disabled");
        if (_sortie.Phase != WardenPhase.Returning && (!IsAssignedToActiveStation || _needs.AnyNeedIsInCriticalState()))
            return Retreat(WardenResponseReason.Interrupted, "Response interrupted");

        // A teammate can put out the target during the wind-up or while this
        // worker is waiting for the next simulation step. Adjust aim only on
        // an owned actor tick, without starting a new walk or resetting time.
        if (NeedsFireTarget && !_field.CanSuppress(_target.CellIndex) && !KeepLoadedApproach())
            return Retreat(WardenResponseReason.TargetGone, "Fire no longer burning");

        _sortie.Advance(deltaTimeInHours);
        if (_sortie.HoursInPhase > 2)
            return Finish(WardenResponseReason.TimedOut, "Response timed out; water retained");
        if (_needsReturnRoute)
        {
            _needsReturnRoute = false;
            return Retreat(ResponseReason, "Replanning return route");
        }
        if (_restoreWalk && !RestoreWalk())
            return Retreat(WardenResponseReason.UnsafeRoute, "Saved route no longer safe");

        return _sortie.Phase switch
        {
            WardenPhase.Retargeting => ContinueAfterFoam(),
            WardenPhase.Applying or WardenPhase.AwaitingApplication => WaitForSpray(),
            _ => FollowRoute(deltaTimeInHours)
        };
    }

    // Movement and spray preparation can run on different ticks. Check
    // the assignment again before offering any water to the simulator.
    private bool IsAssignedToActiveStation =>
        _station is not null && _station && _station.Operational && _station.Enabled &&
        _worker.Employed && _worker.Workplace == _station.Workplace;

    private bool NeedsFireTarget => _sortie.Phase is WardenPhase.Fetching or WardenPhase.Approaching
        or WardenPhase.Applying or WardenPhase.AwaitingApplication;

    private FireWalkMode CurrentWalkMode() => _sortie.Phase switch
    {
        WardenPhase.Fetching or WardenPhase.Approaching => FireWalkMode.Outbound,
        WardenPhase.Returning => FireWalkMode.Escape,
        _ => FireWalkMode.Ignore
    };

    private bool RestoreWalk()
    {
        // Native load may restore a paused path even for a stationary worker.
        // Stop it before deciding whether this phase needs a fresh route.
        _movement.Stop();
        _restoreWalk = false;
        return CurrentWalkMode() == FireWalkMode.Ignore || LaunchWalk(_route.End);
    }

    private ExecutorStatus WaitForSpray()
    {
        if (!CanSpray(out _)) return Retreat(WardenResponseReason.TargetUnavailable, "Target no longer eligible");
        Status = _sortie.AwaitingApplication ? "Applying water" : "Preparing spray";
        return ExecutorStatus.Running;
    }

    private ExecutorStatus FollowRoute(float hours)
    {
        if (!_movement.RefreshIfNeeded()) return RerouteOrRetreat();
        var walkStatus = _movement.Tick(hours);
        if (walkStatus == ExecutorStatus.Running) return walkStatus;
        if (_route.Via.HasValue) return ContinueAtWaypoint(walkStatus);

        // The nozzle must reach the firing position. A station visit can
        // use the worker's navigation access at the building entrance.
        bool approaching = _sortie.Phase == WardenPhase.Approaching;
        bool arrived = approaching ? _field.AtSafeEndpoint(Transform.position, _target.Approach) : At(_route.End);
        if (walkStatus == ExecutorStatus.Failure || !arrived)
        {
            if (approaching)
            {
                (_approaches ??= new()).Reject(_route.End, _field.Revision);
                Debug.Log($"wildfire_warden_approach_interrupted cell={_target.CellIndex} status={walkStatus} " +
                    $"destination={_route.End} position={Transform.position} access={_navigator.CurrentAccessOrPosition()}");
            }
            return Retreat(WardenResponseReason.Interrupted, "Route interrupted before arrival");
        }

        if (_sortie.Phase == WardenPhase.Fetching) return FillAtStation();
        if (approaching)
        {
            _sortie.Arrived(arrived);
            return ExecutorStatus.Running;
        }
        return FinishReturn();
    }

    private ExecutorStatus ContinueAtWaypoint(ExecutorStatus walkStatus)
    {
        if (walkStatus == ExecutorStatus.Failure || !_field.AtSafeEndpoint(Transform.position, _route.Current))
            return Retreat(WardenResponseReason.Interrupted, "Did not reach safe waypoint");
        _movement.Stop();
        _route = _route.Next();
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), _route.Current))
            return RerouteOrRetreat();
        return _movement.Launch(_route.Current) ? ExecutorStatus.Running :
            Retreat(WardenResponseReason.UnsafeRoute, "Approach interrupted");
    }

    private ExecutorStatus FillAtStation()
    {
        if (_station is null || !_route.IsFinalAccess(_station.Access.Accesses))
            return Retreat(WardenResponseReason.NoAccess, "Station entrance changed");
        if (!_equipment.TryFill(_station.Inventory, _reserver))
            return Retreat(WardenResponseReason.NoWater, "Reserved water unavailable");

        _sortie.Filled();
        if (!LaunchWalk(_target.Approach))
            return Retreat(WardenResponseReason.UnsafeRoute, "Fire approach became unsafe");
        Status = "Carrying water to fire";
        return ExecutorStatus.Running;
    }

    private ExecutorStatus FinishReturn()
    {
        if (_station is not null && _station && _route.IsFinalAccess(_station.Access.Accesses))
            _equipment.TryReturn(_station.Inventory);
        return _equipment.Loaded
            ? Finish(WardenResponseReason.WaterRetained, "Water retained for next response")
            : Finish(WardenResponseReason.Complete, "Response complete");
    }

    private bool KeepLoadedApproach()
    {
        if (_sortie.Phase == WardenPhase.Fetching || !_equipment.Loaded ||
            _station is null || _station.Access.Accesses.Count == 0) return false;
        Vector3? standing = _sortie.Phase == WardenPhase.Approaching ? null : Transform.position;
        int next = _targets.ReplacementAtApproach(_station.Access.Accesses[0], _target, standing);
        if (next < 0) return false;
        _target = _target with { CellIndex = next };
        return true;
    }

    // Only search after the new field is available, never inside the
    // resource commit. The next approach has the same checks as a fresh trip.
    private ExecutorStatus ContinueAfterFoam()
    {
        if (!_equipment.Loaded || _equipment.Primed || _station is null || _station.Access.Accesses.Count == 0)
            return Retreat(WardenResponseReason.Interrupted, "Cannot continue with water");
        // The first stop may already cover a second flame. Keep the normal
        // wind-up and receipt, but do not send the worker on a needless walk.
        if (KeepLoadedApproach())
        {
            _sortie.Begin(alreadyLoaded: true);
            _sortie.Arrived(physicallyAtApproach: true);
            ResponseReason = WardenResponseReason.None;
            Status = "Preparing spray";
            return ExecutorStatus.Running;
        }
        var dispatch = _targets.FindTarget(_navigator.CurrentAccessOrPosition(), _station.Access.Accesses[0], _approaches);
        if (dispatch.Reason != WardenResponseReason.None)
            return Retreat(dispatch.Reason, "No eligible follow-up target");
        _target = dispatch.Target;
        _sortie.Begin(alreadyLoaded: true);
        if (!BeginApproach(dispatch.Route))
            return Retreat(WardenResponseReason.UnsafeRoute, "Follow-up approach unsafe");
        ResponseReason = WardenResponseReason.None;
        Status = "Carrying remaining water to fire";
        return ExecutorStatus.Running;
    }

    // A worker standing on a flag can have a navigation access one tile away.
    // Spray from the worker's position. Keep access coordinates for station visits.
    private bool CanSpray(out Vector3 target)
    {
        var position = Transform.position;
        return _targets.TryCenter(_target.CellIndex, out target) && _equipment.Loaded &&
            _field.AtSafeEndpoint(position, _target.Approach) && WardenTargetSelector.InReach(target, position) &&
            _field.ClearDrop(target, _target.Approach) &&
            _field.CanSuppress(_target.CellIndex);
    }

    bool INativeWaterApplicationProducer.TryPrepareApplication(out FireSimChange input, out Action commit) =>
        TryPrepareApplication(out input, out commit);

    internal bool TryPrepareApplication(out FireSimChange input, out Action commit)
    {
        input = default;
        commit = null!;
        if (!OwnsPendingSpray || !_equipment.Loaded || !_field.Ready ||
            !IsAssignedToActiveStation || _mortal.Dead || _mortal.ShouldDie || _needs.AnyNeedIsInCriticalState() ||
            !CanSpray(out var target)) return false;
        input = new FireSimChange(_target.CellIndex, AddWater: 3);
        commit = PrepareDischarge(_target.CellIndex, target, _equipment.Primed);
        return true;
    }

    private bool OwnsPendingSpray => _sortie.AwaitingApplication && _behaviorManager.IsRunningExecutor<WardenExecutor>();

    private Action PrepareDischarge(int cell, Vector3 target, bool foam) => () =>
    {
        // The simulation has swapped buffers. Check the original intent,
        // never the new fire field (the spray may just have extinguished it).
        if (!OwnsPendingSpray || _target.CellIndex != cell)
            throw new InvalidOperationException("Warden lost ownership of the prepared spray.");
        _equipment.Discharge(foam);
        _sortie.Applied(foam);
        (_approaches ??= new()).RecordSpray(cell, _field.Revision);
        AppliedAt = target;
        AppliedFoam = foam;
        SprayNumber++;
        ResponseReason = WardenResponseReason.Applied;
        _restoreWalk = true;
        // Save the verified stop until the next actor tick. That tick plans
        // the return or foam follow-up from the current native access.
        _route = new(_field.Revision, _target.Approach, null);
        Status = foam ? "Foam applied" : "Water applied";
        _needsReturnRoute = !foam;
    };

    private bool _needsReturnRoute;
    private ExecutorStatus Retreat(WardenResponseReason responseReason, string reason)
    {
        // Set the phase first: a stopped native walk reports Success, not cancellation.
        _sortie.Cancel();
        ReleaseReservation();
        _movement.Stop();
        var accesses = _station is not null && _station ? _station.Access.Accesses : Enumerable.Empty<Vector3>();
        if (!_field.TryWardenReturn(_navigator.CurrentAccessOrPosition(), accesses, out _route))
            return Finish(WardenResponseReason.NoSafeReturn, reason + "; no safe route, water retained");
        _restoreWalk = true; // Replan on the next executor tick after the synchronous native stop.
        ResponseReason = responseReason;
        Status = reason + "; withdrawing";
        return ExecutorStatus.Running;
    }

    // One new search per changed observation. A bend cannot reset the
    // sortie timeout, spend the load or satisfy arrival at the spray site.
    private ExecutorStatus RerouteOrRetreat()
    {
        if (_sortie.Phase == WardenPhase.Approaching && _equipment.Loaded && _field.Revision != _route.Revision)
        {
            _movement.Stop();
            if (LaunchWalk(_target.Approach)) return ExecutorStatus.Running;
        }
        return Retreat(WardenResponseReason.UnsafeRoute, "Installed route became unsafe");
    }

    // A loaded Warden starts from the point just checked. Refilling and
    // restoring a save always require a new plan from the actual position.
    private bool BeginApproach(DeliveryRoute approach)
    {
        if (approach.Revision != _field.Revision) return LaunchWalk(_target.Approach);
        _route = approach;
        return _equipment.Loaded && _movement.Launch(_route.Current);
    }

    private bool LaunchWalk(Vector3 destination)
    {
        if (_sortie.Phase == WardenPhase.Approaching)
        {
            return _equipment.Loaded &&
                _field.TryPlanDelivery(_navigator.CurrentAccessOrPosition(), _target.Approach, out _route) &&
                _movement.Launch(_route.Current);
        }
        bool returning = _sortie.Phase == WardenPhase.Returning;
        if (!returning) _route = new(_field.Revision, destination, null);
        return _field.SafeRoute(_navigator.CurrentAccessOrPosition(), _route.Current, returning) &&
            _movement.Launch(_route.Current);
    }
    private bool At(Vector3 destination) => _navigation.InStoppingProximity(_navigator.CurrentAccessOrPosition(), destination);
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
        state.Set(DestinationKey, _route.End);
    }
    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        AppliedAt = null;
        _approaches = null;
        _sortie.Restore(state.Get(PhaseKey), state.Get(HoursKey));
        _restoreWalk = false;
        _needsReturnRoute = false;
        if (_sortie.Phase == WardenPhase.Idle) return; // Never stop or pause somebody else's saved walk.
        if (state.Has(StationKey)) state.GetObsoletable(StationKey, _references.Of<WardenStation>(), out _station);
        _target = new WardenTarget(state.Get(CellKey), state.Get(ApproachKey));
        _route = new(-1, state.Get(DestinationKey), null);
        _restoreWalk = true; // Physical stop is deferred until our first owned tick after world loading.
        _needsReturnRoute = _sortie.Phase == WardenPhase.Returning;
    }
}
