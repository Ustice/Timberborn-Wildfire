using Wildfire.Timberborn.FireSafety;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.CharacterModelSystem;
using Timberborn.CharacterNavigation;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.GameDistricts;
using Timberborn.MortalSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.Persistence;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Ash;

internal enum AshLaunch
{
    Started, AlreadyActive, FieldNotReady, ResourcesIndeterminate, HandsOccupied,
    ReservationOccupied, UnsafeRoute, CapacityReservationFailed, UnreachableTarget
}

/// <summary>One receipted ash unit, from actual arrival through guarded native deposit.</summary>
public sealed class AshHarvestExecutor : BaseComponent, IExecutor, IAwakableComponent, IPostInitializableEntity, IDeletableEntity
{
    private static readonly ComponentKey Key = new("Wildfire.AshHarvestExecutor");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<float> HoursKey = new("Hours");
    private static readonly PropertyKey<Workplace> WorkplaceKey = new("Workplace");
    private static readonly PropertyKey<int> GradeKey = new("AshContamination");
    private static readonly PropertyKey<int> CellKey = new("Cell");
    private static readonly PropertyKey<Vector3> TargetKey = new("Target");
    private readonly TimberbornFireRuntime _runtime;
    private readonly FireSafetyField _field;
    private readonly NativeResourceCoordinator _resources;
    private readonly ReferenceSerializer _references;
    private readonly INavigationService _navigation;
    private readonly AshHarvestRecovery _recovery;
    private readonly AshHarvestCycle _cycle = new();
    private AshHarvestCargo _cargo = null!;
    private TimberbornFireWalk _ownedWalk = null!;
    private Navigator _navigator = null!;
    private Citizen _citizen = null!;
    private BehaviorManager _behavior = null!;
    private Worker _worker = null!;
    private NeedManager _needs = null!;
    private Mortal _mortal = null!;
    private Workplace? _workplace;
    private int _cell;
    private Vector3 _target;
    private DeliveryRoute _route;
    private bool _needsReturnRoute;
    private bool _restored;
    private bool _picking;
    private bool _waitingForObservation;
    public AshHarvestPhase Phase => _cycle.Phase;
    internal void ReportTrip(AshTripSurvey survey) => survey.Include(_cell, _cycle);
    private AshRouteFailures? _failedRoutes;
    internal AshRouteFailures FailedRoutes => _failedRoutes ??= new();
    private void DeferRoute(int cell) => FailedRoutes.Record(cell, _field.Revision);

    // The native panel can open on a paused load before the first worker tick.
    // The phase survives a save. Detours and observation failures need fresh evidence.
    public string StatusKey => Phase switch
    {
        AshHarvestPhase.Approaching => "Wildfire.Ash.Approaching",
        AshHarvestPhase.Harvesting => "Wildfire.Ash.Harvesting",
        AshHarvestPhase.ReadyToCollect => "Wildfire.Ash.WaitingReceipt",
        AshHarvestPhase.Returning when !_restored && !_needsReturnRoute && _route.Via.HasValue => "Wildfire.Ash.Detour",
        AshHarvestPhase.Returning => "Wildfire.Ash.Returning",
        AshHarvestPhase.HoldingForDeposit when _waitingForObservation => "Wildfire.Ash.NoObservation",
        AshHarvestPhase.HoldingForDeposit => "Wildfire.Ash.Holding",
        _ => "Wildfire.Ash.Ready"
    };

    public AshHarvestExecutor(TimberbornFireRuntime runtime, FireSafetyField field,
        NativeResourceCoordinator resources, ReferenceSerializer references, INavigationService navigation, AshHarvestRecovery recovery)
    { _runtime = runtime; _field = field; _resources = resources; _references = references; _navigation = navigation; _recovery = recovery; }

    public void Awake()
    {
        _ownedWalk = TimberbornFireWalk.Create(this, _field, () => Phase is AshHarvestPhase.Approaching or AshHarvestPhase.Returning
            ? (_cycle.HasCargo ? FireWalkMode.Escape : FireWalkMode.Outbound)
            : FireWalkMode.Ignore);
        _navigator = GetComponent<Navigator>();
        _citizen = GetComponent<Citizen>();
        _behavior = GetComponent<BehaviorManager>();
        _worker = GetComponent<Worker>();
        _needs = GetComponent<NeedManager>();
        _mortal = GetComponent<Mortal>();
        _cargo = new AshHarvestCargo(GetComponent<GoodCarrier>(), GetComponent<GoodReserver>(), _resources, _cycle);
        _resources.Register(this);
    }

    public void PostInitializeEntity()
    {
        if (Phase is AshHarvestPhase.Harvesting or AshHarvestPhase.ReadyToCollect) SetPicking(true);
    }

    // Native gatherers share Working with other jobs. Only release a pose we started.
    private void SetPicking(bool active)
    {
        if (_picking == active) return;
        GetComponent<CharacterAnimator>().SetBool("Working", active);
        _picking = active;
    }

    public bool TryLaunch(Workplace workplace, Inventory inventory, AshHarvestTarget target) =>
        Launch(workplace, inventory, target) == AshLaunch.Started;

    internal AshLaunch Launch(Workplace workplace, Inventory inventory, AshHarvestTarget target)
    {
        if (Phase != AshHarvestPhase.Idle) return AshLaunch.AlreadyActive;
        if (!_field.Ready) return AshLaunch.FieldNotReady;
        if (_resources.IsIndeterminate) return AshLaunch.ResourcesIndeterminate;
        if (!_cargo.Empty) return AshLaunch.HandsOccupied;
        if (_cargo.HasAnyReservation) return AshLaunch.ReservationOccupied;
        TimberbornOwnedWalker.Verify();
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), target.WalkPosition))
        {
            DeferRoute(target.CellIndex);
            return AshLaunch.UnsafeRoute;
        }
        _workplace = workplace;
        _cycle.SelectGrade(target.Contamination);
        _cell = target.CellIndex;
        _target = target.WalkPosition;
        if (!_cargo.TryReserve(inventory, _cycle.Begin)) return AshLaunch.CapacityReservationFailed;
        if (LaunchWalk(_target)) return AshLaunch.Started;

        DeferRoute(_cell);
        CancelBeforeReceipt();
        return AshLaunch.UnreachableTarget;
    }

    public ExecutorStatus Tick(float hours)
    {
        if (Phase == AshHarvestPhase.Idle) return ExecutorStatus.Success;
        if (!_behavior.IsRunningExecutor<AshHarvestExecutor>())
            throw new InvalidOperationException("Ash movement requires native executor ownership.");
        if (_mortal.Dead || _mortal.ShouldDie)
        {
            SetPicking(false);
            _ownedWalk.Stop();
            if (!_resources.IsIndeterminate)
                _resources.TransferInventory(() => { _cargo.ReleaseReservation(); _cycle.Finish(); });
            else _cycle.Finish(); // The existing unsafe-save guard remains; mortality must still win.
            return ExecutorStatus.Failure; // Native mortality owns its ordinary carried-good loss; no refund or mint.
        }
        if (_resources.IsIndeterminate)
        {
            SetPicking(false);
            // Keep the installed path intact, but do not let an unmonitored owned mover keep walking.
            _ownedWalk.RejectRoute();
            return ExecutorStatus.Running;
        }
        // Only this tick may resume a saved approach. A failed pickup can
        // release the worker before we reach the walk below.
        bool resume = _restored;
        if (resume)
        {
            CompleteCargoLoad();
            _restored = false;
            _cargo.Validate();
            _ownedWalk.Stop();
            _needsReturnRoute = _cycle.HasCargo;
        }
        if (!_cycle.HasCargo && (!JobActive || !_field.Ready || _cargo.ReservedDestination is null ||
            !_runtime.IsAshAvailable(_cell, _cycle.Contamination)))
            return CancelBeforeReceipt();
        if (!_field.ObservationAvailable)
            return _cycle.HasCargo ? Hold(waitingForObservation: true) : CancelBeforeReceipt();
        _cycle.Advance(hours);
        return _cycle.HasCargo ? Deliver(hours) : PickUp(hours, resume);
    }

    private ExecutorStatus Deliver(float hours)
    {
        if (!_needsReturnRoute && _cycle.WaitingForStorage) return ExecutorStatus.Running;
        bool retry = Phase == AshHarvestPhase.HoldingForDeposit;
        if (retry || _needsReturnRoute || _cargo.ReservedDestination is null)
        {
            _needsReturnRoute = false;
            if (!PlanReturn())
            {
                if (retry || _needs.AnyNeedIsInCriticalState()) _recovery.Request(this);
                return Hold();
            }
        }
        return WalkAndDeposit(hours);
    }

    private ExecutorStatus PickUp(float hours, bool resume)
    {
        if (resume && Phase == AshHarvestPhase.Approaching && !LaunchWalk(_target))
        {
            DeferRoute(_cell);
            return CancelBeforeReceipt();
        }
        if (Phase is AshHarvestPhase.Harvesting or AshHarvestPhase.ReadyToCollect)
        {
            if (!AtAsh() || _cargo.ReservedDestination is null)
                return CancelBeforeReceipt();
            return ExecutorStatus.Running;
        }
        var status = AdvanceWalk(hours);
        if (status == ExecutorStatus.Running) return status;
        _ownedWalk.Stop();
        bool arrived = status != ExecutorStatus.Failure && AtAsh();
        if (!arrived) { DeferRoute(_cell); return CancelBeforeReceipt(); }
        _cycle.Arrived(arrived);
        SetPicking(true);
        _failedRoutes?.Arrived(_field.Revision);
        return ExecutorStatus.Running;
    }

    internal bool TryPrepareCollection(out FireSimAshCollectionInput input, out Action<FireSimAshCollectionReceipt> commit)
    {
        input = default; commit = null!;
        if (Phase != AshHarvestPhase.ReadyToCollect || !_behavior.IsRunningExecutor<AshHarvestExecutor>() ||
            !JobActive || !_field.Ready || !_cargo.Empty || _cargo.ReservedDestination is null ||
            !AtAsh() || !_runtime.IsAshAvailable(_cell, _cycle.Contamination)) return false;
        input = new FireSimAshCollectionInput(_cell, 1, _cycle.Contamination);
        commit = receipt =>
        {
            if (receipt.CellIndex != _cell || receipt.Requested != 1 || receipt.Collected > 1 ||
                receipt.RequiredContamination != _cycle.Contamination)
                throw new InvalidOperationException("Unexpected ash receipt identity.");
            SetPicking(false);
            _cargo.Receive(receipt.Collected);
            _needsReturnRoute = _cycle.HasCargo;
            if (!_cycle.HasCargo)
            {
                // A receipt can end the restored job before its first tick.
                _restored = false;
                _ownedWalk.ReleasePause();
            }
#if WILDFIRE_STAGE_TRACE
            if (receipt.Collected > 0)
                _runtime.StageLog.Info($"wildfire_ash_pickup cell={receipt.CellIndex} units={receipt.Collected} band={receipt.RequiredContamination}");
#endif
        };
        return true;
    }

    private bool JobActive => _workplace is not null && _workplace && _workplace.Enabled &&
        _worker.Employed && _worker.Workplace == _workplace && !_needs.AnyNeedIsInCriticalState() && !_mortal.Dead && !_mortal.ShouldDie;

    private bool PlanReturn()
    {
        _ownedWalk.Stop();
        _cycle.Return();
        if (_cargo.ReservedDestination is { } reserved && TryWalkToInventory(reserved)) return true;

        _resources.TransferInventory(_cargo.ReleaseReservation);
        if (_cargo.HasAnyReservation) return false;
        if (_workplace is not null && _workplace &&
            TryReserveAndWalk(_workplace.GetComponent<FertileAshOutput>().Inventory)) return true;

        foreach (var store in AshDeliverySites.InDistrict(_citizen, _navigator, _cargo.Unit))
            if (TryReserveAndWalk(store)) return true;
        return false;
    }

    private bool TryReserveAndWalk(Inventory? inventory)
    {
        if (inventory is null || !inventory || !inventory.Enabled || !inventory.HasUnreservedCapacity(_cargo.Unit)) return false;
        if (!TrySafeAccess(inventory, out var position) || !_cargo.TryReserve(inventory)) return false;
        if (LaunchWalk(position)) return true;
        _resources.TransferInventory(_cargo.ReleaseReservation);
        return false;
    }
    // Only the inventory with an existing reservation gets a detour.
    // Alternatives in the district still use the cheaper direct test.
    private bool TryWalkToInventory(Inventory inventory)
    {
        if (!_field.TryPlanReturn(_navigator.CurrentAccessOrPosition(), Accesses(inventory), out _route) ||
            !ReferenceEquals(_cargo.ReservedDestination, inventory)) return false;
        return _ownedWalk.Launch(_route.Current);
    }
    private bool TrySafeAccess(Inventory inventory, out Vector3 position)
    {
        foreach (var access in Accesses(inventory))
            if (_field.SafeRoute(_navigator.CurrentAccessOrPosition(), access, escaping: true)) { position = access; return true; }
        position = default; return false;
    }
    private static IEnumerable<Vector3> Accesses(Inventory inventory)
    {
        var accessibles = new List<Accessible>();
        inventory.GetComponents(accessibles);
        return accessibles.Where(access => access.ValidAccessible).SelectMany(access => access.Accesses);
    }
    private ExecutorStatus WalkAndDeposit(float hours)
    {
        var status = AdvanceWalk(hours);
        if (status == ExecutorStatus.Failure) return Hold();
        if (status == ExecutorStatus.Running) return status;
        if (_route.Via.HasValue) return ContinueReturn();
        if (_cargo.ReservedDestination is not { } destination || !_route.IsFinalAccess(Accesses(destination)) ||
            !_field.AtSafeEndpoint(_navigator.CurrentAccessOrPosition(), _route.End))
            return Hold();
        _ownedWalk.Stop();
        if (!_cargo.TryDeposit()) return Hold();
        _ownedWalk.ReleasePause();
        return ExecutorStatus.Success;
    }
    private ExecutorStatus ContinueReturn()
    {
        // A stopped native walk can report success. Check the actual worker
        // at each bend and the latest smoke before starting the next leg.
        if (_cargo.ReservedDestination is null || !_field.AtSafeEndpoint(Transform.position, _route.Current))
            return Hold();
        _ownedWalk.Stop();
        _route = _route.Next();
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), _route.Current) ||
            !_ownedWalk.Launch(_route.Current)) return Hold();
        return ExecutorStatus.Running;
    }

    // A building can report its entrance while the worker stands on a
    // different tile. Only the final storage leg uses the native access.
    private ExecutorStatus AdvanceWalk(float hours) =>
        _cycle.Hours > 4 || !_ownedWalk.RefreshIfNeeded() ? ExecutorStatus.Failure : _ownedWalk.Tick(hours);
    private bool LaunchWalk(Vector3 destination)
    {
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), destination, _cycle.HasCargo)) return false;
        _route = new(_field.Revision, destination, null);
        return _ownedWalk.Launch(destination);
    }
    private bool AtAsh()
    {
        var actual = Transform.position;
        return _navigation.InStoppingProximity(actual, _target) && _field.SafePosition(actual) && _field.SafePosition(_target);
    }
    private ExecutorStatus CancelBeforeReceipt()
    {
        if (_cycle.HasCargo) throw new InvalidOperationException("Receipted ash must be deposited before release.");
        SetPicking(false);
        _ownedWalk.Stop();
        _resources.TransferInventory(() => { _cargo.ReleaseReservation(); _cycle.Finish(); });
        _ownedWalk.ReleasePause();
        return ExecutorStatus.Failure;
    }
    private ExecutorStatus Hold(bool waitingForObservation = false)
    {
        _ownedWalk.Stop();
        _cycle.Hold();
        _waitingForObservation = waitingForObservation;
        return ExecutorStatus.Running;
    }
    internal void CompleteCargoLoad()
    {
        if (_restored && _cycle.HasCargo) _cargo.CompleteLoad(!_mortal.Dead && !_mortal.ShouldDie);
    }

    internal bool CanSetDownAsh => Phase == AshHarvestPhase.HoldingForDeposit &&
        !_mortal.Dead && !_mortal.ShouldDie && !_resources.IsIndeterminate && !_cargo.HasAnyReservation &&
        _behavior.IsRunningExecutor<AshHarvestExecutor>() && _cargo.IsOwnedUnit;

    internal void TrySetDownAsh(NativeRecoveryPile pile)
    {
        var place = pile.At(Transform.position);
        if (place == null) return;
        _cargo.SetDown(place);
        _ownedWalk.ReleasePause();
    }

    public void DeleteEntity()
    {
        SetPicking(false);
        if (_restored && _cycle.HasCargo) _cargo.CompleteLoad(false);
        if (Phase != AshHarvestPhase.Idle && !_resources.IsIndeterminate)
        {
            _resources.TransferInventory(_cargo.ReleaseReservation);
        }
        _ownedWalk.Dispose();
        _resources.Unregister(this);
    }
    public void Save(IEntitySaver saver)
    {
        _resources.ThrowIfSaveUnsafe();
        _cargo.Validate();
        var state = saver.GetComponent(Key);
        state.Set(PhaseKey, (int)Phase); state.Set(HoursKey, _cycle.Hours);
        if (_workplace is not null && _workplace) state.Set(WorkplaceKey, _workplace, _references.Of<Workplace>());
        if (_cycle.Contamination != 0) state.Set(GradeKey, (int)_cycle.Contamination);
        state.Set(CellKey, _cell); state.Set(TargetKey, _target);
    }
    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        _cycle.Restore(state.Get(PhaseKey), state.Get(HoursKey));
        if (state.Has(WorkplaceKey)) state.GetObsoletable(WorkplaceKey, _references.Of<Workplace>(), out _workplace);
        _cycle.SelectGrade(state.Has(GradeKey) ? state.Get(GradeKey) : 0);
        _cell = state.Get(CellKey); _target = state.Get(TargetKey);
        _waitingForObservation = false;
        _restored = Phase != AshHarvestPhase.Idle;
        if (_cycle.HasCargo)
        {
            _cargo.BeginLoad();
            _recovery.ObserveLoad(this);
        }
        // Movement waits for the first owned tick.
    }
}
