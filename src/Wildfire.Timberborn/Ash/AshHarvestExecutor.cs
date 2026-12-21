using Wildfire.Timberborn.FireSafety;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockingSystem;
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
    private bool _replan;
    private bool _restored;
    private bool _picking;
    public AshHarvestPhase Phase => _cycle.Phase;
    internal void ReportTrip(AshTripSurvey survey) => survey.Include(_cell, _cycle);
    private AshRouteFailures? _failedRoutes;
    internal AshRouteFailures FailedRoutes => _failedRoutes ??= new();
    private void DeferRoute(int cell) => FailedRoutes.Record(cell, _field.Revision);

    internal string AdmissionStatus { get; private set; } = "idle";
    public string StatusKey { get; private set; } = "Wildfire.Ash.Ready";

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

    public bool TryLaunch(Workplace workplace, Inventory inventory, AshHarvestTarget target)
    {
        if (Phase != AshHarvestPhase.Idle) return Refuse("already_active");
        if (!_field.Ready) return Refuse("field_not_ready");
        if (_resources.IsIndeterminate) return Refuse("resources_indeterminate");
        if (!_cargo.Empty) return Refuse("hands_occupied");
        if (_cargo.HasAnyReservation) return Refuse("reservation_occupied");
        TimberbornOwnedWalker.Verify();
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), target.WalkPosition))
        {
            DeferRoute(target.CellIndex);
            return Refuse("unsafe_route");
        }
        _workplace = workplace;
        _cycle.SelectGrade(target.Contamination);
        _cell = target.CellIndex;
        _target = target.WalkPosition;
        if (!_cargo.TryReserve(inventory, _cycle.Begin)) return Refuse("capacity_reservation_failed");
        if (!LaunchWalk(_target)) { DeferRoute(_cell); CancelBeforeReceipt(); return Refuse("unreachable_target"); }
        AdmissionStatus = "launched";
        StatusKey = "Wildfire.Ash.Approaching";
        return true;
    }

    private bool Refuse(string reason) { AdmissionStatus = reason; return false; }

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
        if (_restored)
        {
            CompleteCargoLoad();
            _restored = false;
            _cargo.Validate();
            _ownedWalk.Stop();
            _replan = true;
        }
        if (!_cycle.HasCargo && (!JobActive || !_field.Ready || !LiveDestination || !_runtime.IsAshAvailable(_cell, _cycle.Contamination)))
            return CancelBeforeReceipt();
        if (!_field.ObservationAvailable)
            return _cycle.HasCargo ? Hold("Wildfire.Ash.NoObservation") : CancelBeforeReceipt();
        _cycle.Advance(hours);
        if (_cycle.HasCargo)
        {
            if (!_replan && _cycle.WaitingForStorage) return ExecutorStatus.Running;
            if (Phase == AshHarvestPhase.HoldingForDeposit || _replan || !LiveDestination)
            {
                bool retried = Phase == AshHarvestPhase.HoldingForDeposit;
                _replan = false;
                if (!PlanReturn())
                {
                    if (retried || _needs.AnyNeedIsInCriticalState()) _recovery.Request(this);
                    return Hold("Wildfire.Ash.Holding");
                }
            }
            return WalkAndDeposit(hours);
        }
        if (_replan)
        {
            _replan = false;
            if (Phase == AshHarvestPhase.Approaching && !LaunchWalk(_target))
            { DeferRoute(_cell); return CancelBeforeReceipt(); }
        }
        if (Phase is AshHarvestPhase.Harvesting or AshHarvestPhase.ReadyToCollect)
        {
            if (!AtAsh() || !_cargo.HasExactReservation)
                return CancelBeforeReceipt();
            StatusKey = Phase == AshHarvestPhase.ReadyToCollect ? "Wildfire.Ash.WaitingReceipt" : "Wildfire.Ash.Harvesting";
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
            !JobActive || !_field.Ready || !_cargo.Empty || !_cargo.HasExactReservation || !LiveDestination ||
            !AtAsh() || !_runtime.IsAshAvailable(_cell, _cycle.Contamination)) return false;
        input = new FireSimAshCollectionInput(_cell, 1, _cycle.Contamination);
        commit = receipt =>
        {
            if (receipt.CellIndex != _cell || receipt.Requested != 1 || receipt.Collected > 1 ||
                receipt.RequiredContamination != _cycle.Contamination)
                throw new InvalidOperationException("Unexpected ash receipt identity.");
            SetPicking(false);
            _cargo.Receive(receipt.Collected);
#if WILDFIRE_STAGE_TRACE
            if (receipt.Collected > 0)
                UnityEngine.Debug.Log($"wildfire_ash_pickup cell={receipt.CellIndex} units={receipt.Collected} band={receipt.RequiredContamination}");
#endif
            _replan = receipt.Collected == 1;
            if (receipt.Collected == 0) _ownedWalk.ReleasePause();
        };
        return true;
    }

    private bool JobActive => _workplace is not null && _workplace && _workplace.Enabled &&
        _worker.Employed && _worker.Workplace == _workplace && !_needs.AnyNeedIsInCriticalState() && !_mortal.Dead && !_mortal.ShouldDie;
    private bool LiveDestination => _cargo.Destination is { } inventory && inventory && inventory.Enabled && _cargo.HasExactReservation;

    private bool PlanReturn()
    {
        _ownedWalk.Stop();
        _cycle.Return();
        StatusKey = "Wildfire.Ash.Returning";
        if (LiveDestination && TryWalkToInventory(_cargo.Destination!)) return true;
        _resources.TransferInventory(_cargo.ReleaseReservation);
        Inventory? candidate = _workplace is not null && _workplace ? _workplace.GetComponent<FertileAshOutput>().Inventory : null;
        if (TryReserveAndWalk(candidate)) return true;
        if (!_citizen.HasAssignedDistrict) return false;
        var picker = _citizen.AssignedDistrict.GetComponent<DistrictInventoryPicker>();
        candidate = picker.ClosestInventoryWithCapacity(_navigator.CurrentAccessOrPosition(), _cargo.Unit, out _);
        if (TryReserveAndWalk(candidate)) return true;
        return TryOtherDistrictInventories(candidate);
    }
    private bool TryOtherDistrictInventories(Inventory? rejected)
    {
        if (!_citizen.HasAssignedDistrict) return false;
        var start = _navigator.CurrentAccessOrPosition();
        var district = _citizen.AssignedDistrict;
        var registry = district.GetComponent<DistrictInventoryRegistry>();
        // Snapshot membership before reservation callbacks. Native capacity, validity and blocking
        // are rechecked for each attempt; an unsafe nearest inventory must not hide another route.
        var candidates = new List<Inventory>();
        foreach (var inventory in registry.ActiveInventoriesWithCapacity(_cargo.Unit.GoodId))
            if (inventory && inventory != rejected) candidates.Add(inventory);
        var alternatives = candidates.OrderBy(inventory => Vector3.Distance(start, inventory.Transform.position)).ToArray();
        foreach (var inventory in alternatives)
        {
            if (!_citizen.HasAssignedDistrict || !ReferenceEquals(_citizen.AssignedDistrict, district)) return false;
            if (!inventory || !inventory.Enabled || !inventory.HasUnreservedCapacity(_cargo.Unit) ||
                !registry.ActiveInventoriesWithCapacity(_cargo.Unit.GoodId).Contains(inventory) ||
                !inventory.GetComponent<IInventoryValidator>().ValidInventory ||
                !inventory.GetComponent<BlockableObject>().IsUnblocked) continue;
            var access = inventory.GetEnabledComponent<Accessible>();
            if (access is null || !access.IsReachableUnlimitedRange(start)) continue;
            if (TryReserveAndWalk(inventory)) return true;
        }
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
            !LiveDestination || _cargo.Destination != inventory) return false;
        if (!_ownedWalk.Launch(_route.Current)) return false;
        if (_route.Via.HasValue) StatusKey = "Wildfire.Ash.Detour";
        return true;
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
        if (status == ExecutorStatus.Failure) return Hold("Wildfire.Ash.Holding");
        if (status == ExecutorStatus.Running) return status;
        if (_route.Via.HasValue) return ContinueReturn();
        if (!LiveDestination || !_route.IsFinalAccess(Accesses(_cargo.Destination!)) ||
            !_field.AtSafeEndpoint(_navigator.CurrentAccessOrPosition(), _route.End))
            return Hold("Wildfire.Ash.Holding");
        _ownedWalk.Stop();
        if (!_cargo.TryDeposit()) return Hold("Wildfire.Ash.Holding");
        _ownedWalk.ReleasePause();
        StatusKey = "Wildfire.Ash.Ready";
        return ExecutorStatus.Success;
    }
    private ExecutorStatus ContinueReturn()
    {
        // A stopped native walk can report success. Check the actual worker
        // at each bend and the latest smoke before starting the next leg.
        if (!LiveDestination || !_field.AtSafeEndpoint(Transform.position, _route.Current))
            return Hold("Wildfire.Ash.Holding");
        _ownedWalk.Stop();
        _route = _route.Next();
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), _route.Current) ||
            !_ownedWalk.Launch(_route.Current)) return Hold("Wildfire.Ash.Holding");
        if (!_route.Via.HasValue) StatusKey = "Wildfire.Ash.Returning";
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
        StatusKey = "Wildfire.Ash.Ready";
        return ExecutorStatus.Failure;
    }
    private ExecutorStatus Hold(string reason)
    {
        _ownedWalk.Stop(); _cycle.Hold(); StatusKey = reason;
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
        StatusKey = "Wildfire.Ash.Ready";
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
        _restored = Phase != AshHarvestPhase.Idle;
        if (_cycle.HasCargo)
        {
            _cargo.BeginLoad();
            _recovery.ObserveLoad(this);
        }
        // Movement waits for the first owned tick.
    }
}
