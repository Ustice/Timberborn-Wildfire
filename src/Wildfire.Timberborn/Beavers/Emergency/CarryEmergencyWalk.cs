using Timberborn.BehaviorSystem;
using Timberborn.BlockingSystem;
using Timberborn.Carrying;
using Timberborn.CharacterControlSystem;
using Timberborn.CharacterNavigation;
using Timberborn.Characters;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.WalkingSystem;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Beavers.Emergency;

// Only an opted-in trial or a saved emergency attaches this observer.
// The registered executor remains the native owner throughout a handoff.
internal sealed class CarryEmergencyWalk : IDisposable
{
    private readonly WildfireCarryEmergencyExecutor _owner;
    private readonly NativeResourceCoordinator _resources;
    private readonly CarryEmergencySession _session;
    private readonly FireSafetyField _field;
    private readonly INavigationService _navigation;
    private readonly BehaviorManager _manager;
    private readonly CarryRootBehavior _carryBehavior;
    private readonly WalkToAccessibleExecutor _deliveryWalk;
    private readonly WalkToPositionExecutor _escapeWalk;
    private readonly Walker _walker;
    private readonly TimberbornOwnedWalker _movement;
    private readonly GoodCarrier _carrier;
    private readonly GoodReserver _reserver;
    private readonly Character _character;
    private readonly ControllableCharacter _control;
    private readonly Enterer _enterer;
    private readonly NeedManager _needs;
    private readonly Transform _transform;
    private readonly Guid _id;

    private float _retryCapacityAt;
    private long _lastAirSearch = long.MinValue;
    private Vector3 _refuge;
    private CargoLoadObservation? _loading;
    private bool _restore;
    private bool _routeRejected;
    private bool _launchingDelivery;
    private long _routeRevision = -1;
    private string _lastStatus = "";

    internal CarryEmergencyWalk(WildfireCarryEmergencyExecutor owner, CarryEmergencySession session,
        FireSafetyField field, INavigationService navigation, NativeResourceCoordinator resources)
    {
        _owner = owner;
        _session = session;
        _field = field;
        _navigation = navigation;
        _resources = resources;
        _manager = owner.GetComponent<BehaviorManager>();
        _carryBehavior = owner.GetComponent<CarryRootBehavior>();
        _deliveryWalk = owner.GetComponent<WalkToAccessibleExecutor>();
        _escapeWalk = owner.GetComponent<WalkToPositionExecutor>();
        _walker = owner.GetComponent<Walker>();
        _movement = new TimberbornOwnedWalker(_walker, owner.GetComponent<WalkerMover>());
        _carrier = owner.GetComponent<GoodCarrier>();
        _reserver = owner.GetComponent<GoodReserver>();
        _character = owner.GetComponent<Character>();
        _control = owner.GetComponent<ControllableCharacter>();
        _enterer = owner.GetComponent<Enterer>();
        _needs = owner.GetComponent<NeedManager>();
        _transform = owner.Transform;
        _id = owner.GetComponent<EntityComponent>().EntityId;
        _walker.StartedNewPath += OnStartedNewPath;
    }

    private CarryEmergencyState State => _owner.State;
    internal bool OwnsExecution => _session.Access.Owns(_manager, _carryBehavior, _owner);
    internal void BeginLoad()
    {
        _restore = true;
        _loading?.Dispose();
        _loading = new CargoLoadObservation(_carrier);
        _session.ObserveLoad(this);
    }

    public void Dispose()
    {
        _loading?.Dispose();
        _loading = null;
        _walker.StartedNewPath -= OnStartedNewPath;
    }

    internal void CompleteLoad()
    {
        if (_loading is not { } load) return;
        _loading = null;
        load.Dispose();
        if (load.Removed is not { } goods || !CarryDeliveryReservation.IsDelivery(goods) ||
            _carrier.IsCarrying || !OwnsUnreservedDelivery()) return;

        _session.Safety.Transition(() => RestoreCargo(goods), FreezeFailedMovement);
    }

    private bool OwnsUnreservedDelivery() =>
        _character.Alive && !_control.UnderControl && State.Active && OwnsExecution && !WorkerReservations.HasAny(_reserver);

    private void RestoreCargo(CarriedGood goods) => _resources.TransferInventory(() =>
    {
        _carrier.PutGoodsInHands(goods);
        var actual = _carrier.CarriedGood;
        if (!actual.GoodAmount.Equals(goods.GoodAmount) || actual.Type != goods.Type || !OwnsUnreservedDelivery())
            throw new InvalidOperationException("Restored delivery changed during native load.");
    });

    // Ordinary pre-manager transitions and exact existing-carry path-refresh callbacks may claim ownership.
    // Never replace from IExecutor.Tick then return Success/Failure: native code clears the replacement.
    internal void BeforeBehaviorTick()
    {
        if (!_owner.Ready || !State.Active && !_session.AdmissionsEnabled) return;
        if (_session.Safety.IsPoisoned)
        {
            // The guard is shared by every actor. Pause other owned escapes too, without retrying
            // the failed native stop or changing their still-owned path/reservation state.
            if (State.Active) _movement.RejectRoute();
            return;
        }
        if (State.Active)
        {
            CompleteLoad();
            _session.Safety.Transition(AdvanceOwnership, FreezeFailedMovement);
        }
        else TryAdmit();
        string status = _owner.Status;
        if (_lastStatus == status) return;
        _lastStatus = status;
        Debug.Log($"wildfire_carry_emergency beaver={_id} phase={_owner.Phase} status=\"{status}\"");
    }

    private void AdvanceOwnership()
    {
        if (!OwnsExecution) throw new InvalidOperationException("Carrying emergency lost native executor ownership.");
        if (!_character.Alive || _control.UnderControl)
        {
            StopMovement();
            if (_character.Alive) _movement.ReleasePause(); // Explicit player control; dead movers remain disabled.
            _session.Access.Replace(_manager, _carryBehavior, _owner, null, returnToCarry: false);
            State.Release();
            return; // Native roots handle death or explicit player control, including native goods semantics.
        }
        if (!_field.ObservationAvailable)
        { StopMovement(); State.Hold(CarryEmergencyReason.AwaitingField); return; }
        if (_restore)
        {
            StopMovement();
            _restore = false;
            State.Hold(CarryEmergencyReason.AwaitingDelivery);
        }
        if (!_field.SafePosition(_transform.position))
        {
            if (State.Phase != CarryEmergencyPhase.Escaping || _routeRejected || _walker.Stopped()) TryEscape();
            else CheckEscapeRoute();
            return;
        }
        if (State.Phase == CarryEmergencyPhase.Escaping)
        {
            CheckEscapeRoute();
            if (State.Phase == CarryEmergencyPhase.Escaping && !At(_refuge)) return;
            StopMovement();
            State.Hold(CarryEmergencyReason.AwaitingDelivery);
        }
        if (TryResumeDelivery()) return;
        State.Hold(_needs.AnyNeedIsInCriticalState()
            ? CarryEmergencyReason.CriticalNeeds : CarryEmergencyReason.AwaitingDelivery);
        // Smoke next to a walkable tile can still reach a waiting carrier.
        TryWaitInClearAir();
    }

    private void TryWaitInClearAir()
    {
        long revision = _field.Revision;
        if (_enterer.IsInside || _lastAirSearch == revision) return;
        _lastAirSearch = revision;
        if (_field.WaitingSpot(_transform.position, exit: null) is not { } point || revision != _field.Revision) return;
        StopMovement();
        _refuge = point;
        LaunchEscape();
    }

    private bool CanAdmit() =>
        _session.AdmissionsEnabled && _owner.Ready && !_session.Safety.IsPoisoned &&
        _character.Alive && !_control.UnderControl && !_enterer.IsInside && !_walker.Stopped() &&
        !_needs.AnyNeedIsInCriticalState() &&
        _session.Access.IsNativeDelivery(_manager, _carryBehavior, _deliveryWalk) &&
        ReservationMatches() && _field.Ready;

    private void TryAdmit()
    {
        if (!CanAdmit()) return;
        var remainingPath = _session.Access.ReadRemainingPath(_walker.PathFollower);
        if (remainingPath is null) return;
        if (_field.SafeInstalledPath(_transform.position, remainingPath, escaping: false)) return;
        _session.Safety.Transition(() =>
        {
            ClaimNativeDelivery();
            StopMovement();
            TryEscape();
        }, FreezeFailedMovement);
    }
    private void ClaimNativeDelivery()
    {
        // Recheck exact native owner immediately before mutation, including callback-time admission.
        if (!CanAdmit()) throw new InvalidOperationException("Native carrying admission changed before ownership transfer.");
        _retryCapacityAt = 0;
        State.Begin();
        _session.Access.Replace(_manager, _carryBehavior, _deliveryWalk, _owner, returnToCarry: false);
    }
    private void TryAdmitRefreshedPath()
    {
        if (!CanAdmit() || _field.SafeInstalledPath(_transform.position, _walker.PathCorners, escaping: false)) return;
        _session.Safety.Transition(() =>
        {
            ClaimNativeDelivery();
            _routeRejected = true;
            _movement.RejectRoute(); // Keep FindPath's path intact; next ordinary tick stops/replans.
        }, FreezeFailedMovement);
    }

    private bool ReservationMatches() => CarryDeliveryReservation.Matches(_carrier, _reserver);

    // Only called at a safe position inside the session transition. Reuse
    // native delivery selection, with a route check before reserving space.
    private void RecoverMissingCapacity()
    {
        if (State.Hours < _retryCapacityAt || _resources.IsIndeterminate || _enterer.IsInside ||
            !CarryDeliveryReservation.CanRecover(_carrier, _reserver)) return;
        _retryCapacityAt = State.Hours + .1f;
        var citizen = _owner.GetComponent<Citizen>();
        if (!citizen.HasAssignedDistrict) return;
        var district = citizen.AssignedDistrict;
        Inventory? Select(GoodAmount amount)
        {
            var registry = district.GetComponent<DistrictInventoryRegistry>();
            var navigator = _owner.GetComponent<Navigator>();
            foreach (var store in DistrictDeliverySites.InDistrict(citizen, navigator, amount))
            {
                if (!registry.ActiveInventoriesWithCapacity(amount.GoodId).Contains(store)) continue;
                var access = store.GetEnabledComponent<Accessible>();
                if (access && access.ValidAccessible && HasSafeDeliveryCandidate(access)) return store;
            }
            return null;
        }
        bool StillEligible(Inventory target) =>
            _character.Alive && !_control.UnderControl && !_enterer.IsInside &&
            OwnsExecution &&
            citizen.HasAssignedDistrict && ReferenceEquals(citizen.AssignedDistrict, district) &&
            ReferenceEquals(target.GetComponent<DistrictBuilding>()?.District, district) &&
            target.GetComponent<IInventoryValidator>() is { ValidInventory: true } &&
            target.GetComponent<BlockableObject>() is { IsUnblocked: true };
        CarryDeliveryReservation.TryRecover(_resources, _carrier, _reserver, Select, StillEligible);
    }

    private Accessible? DeliveryAccess()
    {
        if (!ReservationMatches()) return null;
        var access = _reserver.CapacityReservation.Inventory.GetEnabledComponent<Accessible>();
        return access && access.ValidAccessible ? access : null;
    }
    private bool HasSafeDeliveryCandidate(Accessible access) =>
        access.Accesses.Any(position => _field.SafeRoute(_transform.position, position));

    private void TryEscape()
    {
        StopMovement();
        if (!_field.TryRetreat(_transform.position, Array.Empty<Vector3>(), out _refuge))
        { State.Hold(CarryEmergencyReason.NoEscape); return; }
        LaunchEscape();
    }

    private void LaunchEscape()
    {
        State.Escape();
        _routeRejected = false;
        var result = _escapeWalk.Launch(_refuge);
        if (_routeRejected || result == ExecutorStatus.Failure || result == ExecutorStatus.Success && !At(_refuge))
        { StopMovement(); State.Hold(CarryEmergencyReason.NoEscape); }
        else _movement.ReleasePause();
    }
    private void CheckEscapeRoute()
    {
        // Replanning from a partly traversed turn can send a loaded worker
        // around the same corner indefinitely. Keep a safe native route.
        long revision = _field.Revision;
        if (!_routeRejected && _routeRevision != revision && !_walker.Stopped())
        {
            if (_field.SafeRemainingPath(_transform.position, _walker.PathFollower, escaping: true))
                _routeRevision = revision;
            else _walker.RefreshPath();
        }
        if (_routeRejected || _walker.Stopped() && !At(_refuge))
        { StopMovement(); State.Hold(CarryEmergencyReason.NoEscape); }
    }
    private bool TryResumeDelivery()
    {
        RecoverMissingCapacity();
        var target = DeliveryAccess();
        if (target is null || !HasSafeDeliveryCandidate(target)) return false;
        _routeRejected = false;
        _launchingDelivery = true;
        ExecutorStatus result;
        try { result = _deliveryWalk.Launch(target); }
        finally { _launchingDelivery = false; }
        var receipt = new CarryDeliveryReceipt(!_routeRejected, result == ExecutorStatus.Running,
            result == ExecutorStatus.Success, target.Accesses.Any(At));
        if (!State.CanRelease(_field.SafePosition(_transform.position), ReservationMatches(), receipt))
        { StopMovement(); return false; }
        _movement.ReleasePause();
        _session.Access.Replace(_manager, _carryBehavior, _owner, _deliveryWalk, returnToCarry: true);
        State.Release();
        return true;
    }
    private void OnStartedNewPath(object sender, StartedNewPathEventArgs args)
    {
        if (!State.Active)
        {
            // A native NavMeshObserver may run after our ordinary interceptor. Exact current carry
            // ownership admits it here; a new Carry.Decide launch has no running executor and fails admission.
            TryAdmitRefreshedPath();
            return;
        }
        try { ValidateInstalledRoute(); }
        catch (Exception exception)
        {
            // Native navigation refresh can call this outside the pre-manager transition.
            _session.Safety.FailMovement(exception, FreezeFailedMovement);
            throw;
        }
    }
    private void ValidateInstalledRoute()
    {
        if (!OwnsExecution)
            throw new InvalidOperationException("Another executor replaced an active carrying emergency.");
        _routeRevision = _field.Revision;
        _routeRejected = _restore || !_owner.Ready || _session.Safety.IsPoisoned ||
            !_launchingDelivery && State.Phase != CarryEmergencyPhase.Escaping ||
            !_field.SafeInstalledPath(_transform.position, _walker.PathCorners, escaping: !_launchingDelivery);
        if (_routeRejected) _movement.RejectRoute();
        // FindPath still reads this path and assigns its destination AFTER the callback. Disable the
        // late mover now; clear native movement after FindPath returns. This also intercepts a native
        // NavMeshObserver refresh before its later WalkerMover tick, regardless of ordinary tick order.
    }
    private bool At(Vector3 position) => _navigation.InStoppingProximity(_transform.position, position);
    private void StopMovement() => _movement.Stop();
    private void FreezeFailedMovement()
    {
        _movement.RejectRoute(); // Always stop late motion, even after a partial handoff released local phase.
        // Clearing a foreign executor's destination can make its next Tick mistake cancellation for
        // arrival. Preserve that path while poisoned; only clear a walk the emergency still owns.
        if (OwnsExecution) _movement.Stop();
    }
}
