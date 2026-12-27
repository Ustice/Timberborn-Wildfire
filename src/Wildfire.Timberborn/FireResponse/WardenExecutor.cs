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
using Timberborn.NeedSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Timberborn.FireResponse;

/// <summary>A registered native executor owns one sortie, including its pending application after reload.</summary>
public sealed partial class WardenExecutor : BaseComponent, IExecutor, IAwakableComponent, IPostInitializableEntity, IDeletableEntity,
    INativeWaterApplicationProducer
{
    private readonly FireSafetyField _field;
    private readonly WardenTargetSelector _targets;
    private readonly NativeResourceCoordinator _delivery;
    private readonly ReferenceSerializer _references;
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
    private Guid _entityId;
    public WardenPhase Phase => _sortie.Phase;

    // The native executor owns the gear. An interrupted trip can leave
    // both an old phase and a full tank on an off-duty worker.
    private bool Alive => _mortal && !_mortal.Dead && !_mortal.ShouldDie;
    internal bool WearingGear => Alive &&
        ((Phase != WardenPhase.Idle && _behaviorManager && _behaviorManager.IsRunningExecutor<WardenExecutor>()) ||
         (_returnBehavior && _returnBehavior.WearingTank));

    internal WardenEquipment? WornTank => WearingGear ? _equipment : null;

    internal bool HasTankReturn => _returnBehavior &&
        (_returnBehavior.ReturningTank || _returnBehavior.DismissedWithTank) && Alive && _equipment.Loaded;

    internal bool Detouring => _route.Via.HasValue;

    public WardenResponseReason ResponseReason { get; private set; }
    private string _status = "Ready";
    public string Status
    {
        get => _status;
        private set
        {
            if (_status == value) return;
            _status = value;
            Debug.Log($"wildfire_warden beaver={_entityId} phase={Phase} cell={_target.CellIndex} status=\"{value}\"");
        }
    }

    public WardenExecutor(FireSafetyField field, WardenTargetSelector targets, NativeResourceCoordinator delivery,
        ReferenceSerializer references)
    { _field = field; _targets = targets; _delivery = delivery; _references = references; }

    public void Awake()
    {
        _entityId = GetComponent<EntityComponent>().EntityId;
        _behaviorManager = GetComponent<BehaviorManager>();
        _movement = TimberbornFireWalk.Create(this, _field, _sortie.WalkMode);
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

    internal bool HasStation => _worker.Employed && _worker.Workplace.GetComponent<WardenStation>();

    private void OfferUnusedWater()
    {
        if (Phase != WardenPhase.Idle || !_equipment.Loaded) return;
        if (HasStation) _returnBehavior.RetainWardenTank(this);
        else _returnBehavior.AdoptWardenWater();
    }

    public void DeleteEntity()
    {
        ReleaseRefill(Phase);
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
        if (_equipment.Loaded) _returnBehavior.Returned();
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
            var source = station.Inventory;
            _reserver.ReserveExactStockAmount(source, WardenEquipment.Bucket);
            if (!WardenEquipment.ExactRefill(source, _reserver) || !_reserver.HasReservedStock)
            {
                if (WardenEquipment.OwnsRefill(source, _reserver)) _reserver.UnreserveStock();
                return;
            }
            _sortie.Begin(alreadyLoaded: false);
            reserved = true;
        });
        if (!reserved) return Refuse(WardenResponseReason.NoWater, "Reserved water unavailable");

        foreach (var access in station.Access.Accesses)
            if (WalkToRefill(access)) return true;

        ReleaseRefill(Phase);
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
        if (Phase == WardenPhase.Idle) return ExecutorStatus.Success;
        if (!_behaviorManager.IsRunningExecutor<WardenExecutor>())
            throw new InvalidOperationException("Active warden does not own BehaviorManager's executor.");
        if (_mortal.Dead || _mortal.ShouldDie)
        {
            ReleaseRefill(Phase);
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

        // A return belongs to the original station even after a transfer.
        // Critical needs release that worker immediately, with any water.
        if (Phase == WardenPhase.Returning)
        {
            if (_needs.AnyNeedIsInCriticalState())
                return Finish(WardenResponseReason.Interrupted, "Critical needs; water retained");
            return AdvanceTrip(deltaTimeInHours);
        }

        if (!_field.Ready)
            return Retreat(WardenResponseReason.Disabled, "Wildfire disabled");
        if (!IsAssignedToActiveStation || _needs.AnyNeedIsInCriticalState())
            return Retreat(WardenResponseReason.Interrupted, "Response interrupted");

        // A teammate can put out the target during the wind-up or while this
        // worker is waiting for the next simulation step. Adjust aim only on
        // an owned actor tick, without starting a new walk or resetting time.
        if (_sortie.NeedsFireTarget && !_field.CanSuppress(_target.CellIndex) && !KeepLoadedApproach())
            return Retreat(WardenResponseReason.TargetGone, "Fire no longer burning");

        return AdvanceTrip(deltaTimeInHours);
    }

    private ExecutorStatus AdvanceTrip(float deltaTimeInHours)
    {
        _sortie.Advance(deltaTimeInHours);
        if (_sortie.TimedOut)
            return Finish(WardenResponseReason.TimedOut, "Response timed out; water retained");

        var walk = _sortie.TakePendingWalk();
        if (walk == WardenWalk.PlanReturn)
            return Retreat(ResponseReason, "Replanning return route");
        if (walk == WardenWalk.Restart && !RestartWalk())
            return Retreat(WardenResponseReason.UnsafeRoute, "Saved route no longer safe");

        if (_sortie.IsAiming) return WaitForSpray();
        if (Phase == WardenPhase.Retargeting) return ContinueAfterFoam();
        return FollowRoute(deltaTimeInHours);
    }

    // Movement and spray preparation can run on different ticks. Check
    // the assignment again before offering any water to the simulator.
    private bool IsAssignedToActiveStation =>
        _station is not null && _station && _station.Operational && _station.Enabled &&
        _worker.Employed && _worker.Workplace == _station.Workplace;

    private ExecutorStatus FillAtStation()
    {
        if (_station is null || !_route.IsFinalAccess(_station.Access.Accesses))
            return Retreat(WardenResponseReason.NoAccess, "Station entrance changed");
        if (!_equipment.TryFill(_station.Inventory, _reserver))
            return Retreat(WardenResponseReason.NoWater, "Reserved water unavailable");

        _sortie.Filled();
        if (!PlanApproach())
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

    private ExecutorStatus Retreat(WardenResponseReason responseReason, string reason)
    {
        // Cancel before stopping the walk. Native Stop reports success.
        var interrupted = Phase;
        _sortie.Cancel();
        ReleaseRefill(interrupted);
        _movement.Stop();
        var accesses = _station is not null && _station ? _station.Access.Accesses : Enumerable.Empty<Vector3>();
        if (!_field.TryWardenReturn(_navigator.CurrentAccessOrPosition(), accesses, out _route))
            return Finish(WardenResponseReason.NoSafeReturn, reason + "; no safe route, water retained");
        ResponseReason = responseReason;
        Status = reason + "; withdrawing";
        return ExecutorStatus.Running;
    }

    private bool Refuse(WardenResponseReason responseReason, string reason)
    {
        ResponseReason = responseReason;
        Status = reason;
        return false;
    }

    private ExecutorStatus Finish(WardenResponseReason responseReason, string reason)
    {
        ReleaseRefill(Phase);
        _movement.Stop();
        _sortie.Finish();
        AppliedAt = null;
        _movement.ReleasePause();
        OfferUnusedWater();
        ResponseReason = responseReason;
        Status = reason;
        return ExecutorStatus.Success;
    }

    private void ReleaseRefill(WardenPhase phase)
    {
        // The station reference outlives a refill. Disabled inventories can
        // still own reserved stock even when HasReservedStock is false.
        if (phase != WardenPhase.Fetching || _delivery.IsIndeterminate || _station is null ||
            _reserver is null || !WardenEquipment.OwnsRefill(_station.Inventory, _reserver)) return;
        _delivery.TransferInventory(_reserver.UnreserveStock);
    }
}
