using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockingSystem;
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.CharacterNavigation;
using Timberborn.Characters;
using Timberborn.Demolishing;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.MapIndexSystem;
using Timberborn.MortalSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.Persistence;
using Timberborn.Planting;
using Timberborn.TerrainSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Fertilizer;

internal enum FertilizerJobPhase { Idle, Fetching, Approaching, Ready, Ending }

/// <summary>Finite native job. Revalidate carried deliveries after load before falling back to stock recovery.</summary>
public sealed class FertilizerExecutor : BaseComponent, IExecutor, IAwakableComponent, IPostLoadableEntity, IDeletableEntity
{
    private static readonly ComponentKey Key = new("Wildfire.FertilizerJob");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<int> OrderCellKey = new("OrderCell");
    private static readonly PropertyKey<Inventory> SourceKey = new("Source");
    private readonly NativeResourceCoordinator _resources;
    private readonly FireSafetyField _field;
    private readonly INavigationService _navigation;
    private readonly ReferenceSerializer _references;
    private readonly MapIndexService _indices;
    private readonly IThreadSafeColumnTerrainMap _columns;
    private readonly Action<string> _warn = new UnityTimberbornFireLogSink().Warning;
    private FertilizerSatchel _satchel = null!;
    private FertilizerRecoveryRoot _recovery = null!;
    private BehaviorManager _manager = null!;
    private Worker _worker = null!;
    private WorkerWorkingHours _hours = null!;
    private WorkRefuser _refuser = null!;
    private Mortal _mortal = null!;
    private NeedManager _needs = null!;
    private Citizen _citizen = null!;
    private GoodCarrier _carrier = null!;
    private GoodReserver _reserver = null!;
    private Navigator _navigator = null!;
    private Character _character = null!;
    private Planter _planter = null!;
    private Demolisher _demolisher = null!;
    private TimberbornFireWalk _walk = null!;
    private FertilizerJobTarget? _target;
    private FertilizerOrders.Lease? _order;
    private Inventory? _source;
    private int? _savedOrderCell;
    private PlantingTrip? _savedPlot;
    private Vector3 _destination;
    // Intermediate native destinations are disposable. On load the satchel
    // and order are rechecked and the new trip sees the current smoke field.
    private DeliveryRoute _route;
    private bool _launchApproach, _restored, _exited, _disposed;
    private float _elapsedHours;
    internal FertilizerJobPhase Phase { get; private set; }
    internal string AdmissionStatus { get; private set; } = "idle";
    public FireSimAshApplicationOutcome? LastOutcome { get; private set; }

    public FertilizerExecutor(NativeResourceCoordinator resources, FireSafetyField field, INavigationService navigation,
        ReferenceSerializer references, MapIndexService indices, IThreadSafeColumnTerrainMap columns)
    {
        _resources = resources;
        _field = field;
        _navigation = navigation;
        _references = references;
        _indices = indices;
        _columns = columns;
    }
    public void Awake()
    {
        _satchel = GetComponent<FertilizerSatchel>();
        _recovery = GetComponent<FertilizerRecoveryRoot>();
        _manager = GetComponent<BehaviorManager>();
        _worker = GetComponent<Worker>();
        _hours = GetComponent<WorkerWorkingHours>();
        _refuser = GetComponent<WorkRefuser>();
        _mortal = GetComponent<Mortal>();
        _needs = GetComponent<NeedManager>();
        _citizen = GetComponent<Citizen>();
        _carrier = GetComponent<GoodCarrier>();
        _reserver = GetComponent<GoodReserver>();
        _navigator = GetComponent<Navigator>();
        _character = GetComponent<Character>();
        _planter = GetComponent<Planter>();
        _demolisher = GetComponent<Demolisher>();
        _walk = TimberbornFireWalk.Create(this, _field,
            () => !_exited && Phase is (FertilizerJobPhase.Fetching or FertilizerJobPhase.Approaching) ? FireWalkMode.Outbound : FireWalkMode.Ignore);
        _character.Died += OnDied;
        _resources.Register(this);
    }
    private bool Eligible => !_exited && !_mortal.Dead && !_mortal.ShouldDie && _recovery.RecoveryReady &&
        _worker.Employed && _hours.AreWorkingHours && !_refuser.RefusesWork && !_needs.AnyNeedIsInCriticalState() &&
        _citizen.HasAssignedDistrict && !_carrier.IsCarrying && !_planter.PlantingCoordinates.HasValue &&
        !_demolisher.HasReservedDemolishable;
    private bool CurrentJob => Eligible && (_order?.IsCurrent ?? true) && _target is not null &&
        ReferenceEquals(_worker.Workplace, _target.Employer) &&
        ReferenceEquals(_target.Employer.GetComponent<DistrictBuilding>()?.District, _citizen.AssignedDistrict) &&
        _target.IsCurrent(_indices, _columns);
    private bool NoReservations => _reserver.StockReservation.Inventory is null && _reserver.CapacityReservation.Inventory is null;

    internal bool Planting => _target?.Sowing is not null;

    internal bool TryLaunch(Workplace employer, BlockObject? plant, Inventory source, byte limit,
        FertilizerOrders.Lease? order = null, PlantingTrip? sowing = null)
    {
        if (Phase != FertilizerJobPhase.Idle) return Refuse("already_active");
        if (!Eligible) return Refuse($"ineligible_recovery={_recovery.RecoveryReady}_work={_hours.AreWorkingHours}_refusal={_refuser.RefusesWork}");
        if (!_field.Ready) return Refuse("field_not_ready");
        if (_resources.IsIndeterminate) return Refuse("resources_indeterminate");
        bool carried = ReferenceEquals(source, _satchel.Inventory);
        if (!carried && !_satchel.Inventory.IsEmpty) return Refuse("satchel_occupied");
        if (!NoReservations) return Refuse("reservation_occupied");
        if (!string.IsNullOrEmpty(_manager.RunningExecutor.Name)) return Refuse("executor_occupied_" + _manager.RunningExecutor.Name);
        if (!ReferenceEquals(_worker.Workplace, employer)) return Refuse("employment_changed");
        if (carried)
        {
            if (order is null || plant is null || !_satchel.AvailableForOrder) return Refuse("satchel_unavailable");
            return ResumeCarried(employer, plant, order);
        }
        if (!_field.TryObserve(out var observation)) return Refuse("no_observation");
        if (!FertilizerJobTarget.TryCreate(employer, plant, sowing, limit, observation, _indices, _columns, out var target)) return Refuse("invalid_target");
        _target = target;
        _order = order;
        _source = source;
        if (!CurrentJob || !SourceValid() || !source.HasUnreservedStock(FertilizerSatchelStock.Unit))
        { AdmissionStatus = $"offer_job={CurrentJob}_source={SourceValid()}_stock={source.HasUnreservedStock(FertilizerSatchelStock.Unit)}"; return AbandonOffer(); }
        foreach (var point in SourceAccesses().ToArray())
        {
            if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), point)) continue;
            _destination = point;
            _resources.TransferInventory(() =>
            {
                if (!CurrentJob || !SourceValid() || !NoReservations || !source.HasUnreservedStock(FertilizerSatchelStock.Unit)) return;
                _reserver.ReserveExactStockAmount(source, FertilizerSatchelStock.Unit);
                if (!CurrentJob || !SourceValid() || !FertilizerSatchel.ExactStockReservation(source, _reserver))
                    throw new InvalidOperationException("Fertilizer source reservation changed during admission.");
                Phase = FertilizerJobPhase.Fetching;
                _elapsedHours = 0;
                LastOutcome = null;
            });
            if (Phase != FertilizerJobPhase.Fetching) return AbandonOffer();
            try
            {
                if (_walk.Launch(point))
                {
                    sowing?.Reserve();
                    _order?.Report(FertilizerProgress.Delivering);
                    AdmissionStatus = "launched";
                    return true;
                }
            }
            catch { Finish(); throw; }
            Finish();
            return false;
        }
        AdmissionStatus = "no_safe_source_access";
        return AbandonOffer();
    }
    private bool Refuse(string reason) { AdmissionStatus = reason; return false; }
    private bool AbandonOffer() { _order?.Dispose(); _order = null; _target = null; _source = null; return false; }
    private bool SourceValid()
    {
        if (_source is null || !FertilizerJobTarget.Live(_source) || !_source.Enabled || !_source.PublicOutput ||
            ReferenceEquals(_source, _satchel.Inventory) || !_source.Gives(FertilizerSatchelStock.GoodId) || !_citizen.HasAssignedDistrict)
            return false;
        var district = _citizen.AssignedDistrict;
        return ReferenceEquals(_source.GetComponent<DistrictBuilding>()?.District, district) &&
            district.GetComponent<DistrictInventoryRegistry>().Inventories.Contains(_source) &&
            _source.GetComponent<IInventoryValidator>() is { ValidInventory: true } &&
            _source.GetComponent<BlockableObject>() is { IsUnblocked: true };
    }
    private IEnumerable<Vector3> SourceAccesses()
    {
        if (_source is null) yield break;
        var accesses = new List<Accessible>();
        _source.GetComponents(accesses);
        foreach (var access in accesses)
            if (access.ValidAccessible && access.UnblockedSingleAccess is { } point) yield return point;
    }
    private bool At(Vector3 point) => _navigation.InStoppingProximity(_navigator.CurrentAccessOrPosition(), point);
    private bool AtTarget(FertilizerJobTarget target) => target.TreeApproach is { } native
        ? _walk.HasArrivedAt(native) : At(target.Standing);
    internal bool ResumeCarried(Workplace employer, BlockObject? plant, FertilizerOrders.Lease order, PlantingTrip? sowing = null)
    {
        if (!_field.TryObserve(out var observation) ||
            !FertilizerJobTarget.TryCreate(employer, plant, sowing, order.Limit, observation, _indices, _columns, out var target))
            return Refuse("invalid_target");
        _target = target;
        _order = order;
        if (!CurrentJob || !NoReservations || !_satchel.AvailableForOrder) return AbandonOffer();
        sowing?.Reserve();
        _source = null;
        _elapsedHours = 0;
        LastOutcome = null;
        Phase = FertilizerJobPhase.Approaching;
        _launchApproach = true;
        AdmissionStatus = "launched";
        return true;
    }

    // Native planting reservations expire at save/load. Hold the empty plot
    // before another farmer gets a turn, without moving or spending any ash.
    public void PostLoadEntity()
    {
        if (!_restored || Phase is not (FertilizerJobPhase.Approaching or FertilizerJobPhase.Ready) ||
            _savedOrderCell is not int cell || !_worker.Employed || !_satchel.Loaded ||
            _worker.Workplace.GetComponent<FertilizerDesignationWorkplaceBehavior>() is not { } work) return;
        var size = _indices.TerrainSize;
        var grid = new FireGrid(size.x, size.y, size.z);
        if ((uint)cell >= grid.CellCount) return;
        var (x, y, z) = grid.FromIndex(cell);
        _savedPlot = work.SavedPlanting(new Vector3Int(x, y, z));
        _savedPlot?.Reserve();
    }

    private void ReleaseSavedPlot()
    {
        _savedPlot?.Release();
        _savedPlot = null;
    }

    private bool ResumeDelivery()
    {
        // Reacquire synchronously under the full live job checks.
        ReleaseSavedPlot();
        if (Phase is not (FertilizerJobPhase.Approaching or FertilizerJobPhase.Ready) ||
            _savedOrderCell is < 0 || !_field.Ready || !Eligible || !NoReservations || !_satchel.AvailableForOrder ||
            _worker.Workplace.GetComponent<FertilizerDesignationWorkplaceBehavior>() is not { } work)
            return false;
        _walk.Stop();
        if (!work.TryResume(this, _savedOrderCell)) return false;
        _restored = false;
        _savedOrderCell = null;
        return true;
    }

    private bool BeginApproach()
    {
        _launchApproach = false;
        _route = default;
        _destination = _target!.Standing;
        if (_target.TreeApproach is { } native)
        {
            if (!_walk.Launch(native)) return false;
            _order?.Report(FertilizerProgress.Delivering);
            return true;
        }

        var start = _navigator.CurrentAccessOrPosition();
        if (!_field.TryPlanDelivery(start, _destination, out _route))
        {
            _order?.Report(FertilizerProgress.Blocked);
            return false;
        }
        if (!_walk.Launch(_route.Current)) return false;
        _order?.Report(_route.Via.HasValue ? FertilizerProgress.Detour : FertilizerProgress.Delivering);
        return true;
    }

    // The old route has already been rejected. Only a loaded point delivery
    // may replace it, once per changed field, without resetting the job clock.
    private ExecutorStatus RerouteOrFinish()
    {
        if (Phase != FertilizerJobPhase.Approaching || _target?.TreeApproach is not null ||
            _field.Revision == _route.Revision || !CurrentJob || !NoReservations ||
            !_satchel.AvailableForOrder) return Finish();
        _walk.Stop();
        return BeginApproach() ? ExecutorStatus.Running : Finish();
    }

    private ExecutorStatus ContinueApproach()
    {
        if (!_field.AtSafeEndpoint(Transform.position, _route.Current)) return Finish();
        _route = _route.Next();
        // A native arrival may stop short. Recheck from where the worker
        // actually stands, including changes to the field during this leg.
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), _route.Current)) return RerouteOrFinish();
        _walk.Stop();
        return _walk.Launch(_route.Current) ? ExecutorStatus.Running : Finish();
    }

    public ExecutorStatus Tick(float hours)
    {
        if (_exited || _mortal.Dead || _mortal.ShouldDie) { Exit(); return ExecutorStatus.Failure; }
        if (Phase == FertilizerJobPhase.Idle) return ExecutorStatus.Success;
        if (!_manager.IsRunningExecutor<FertilizerExecutor>()) throw new InvalidOperationException("Fertilizer does not own native movement.");
        if (_resources.IsIndeterminate) { _walk.RejectRoute(); return ExecutorStatus.Running; }
        if (_restored && !ResumeDelivery()) return Finish();
        if (Phase == FertilizerJobPhase.Ending)
        {
            // An accepted receipt has already released the order. The worker
            // can plant even when fresh fallout supplied the dose en route.
            if (_target?.Sowing is { } trip && LastOutcome is (FireSimAshApplicationOutcome.Applied or FireSimAshApplicationOutcome.Full) &&
                Eligible && ReferenceEquals(_worker.Workplace, _target.Employer) &&
                _target.IsCurrent(_indices, _columns) && AtTarget(_target) && _field.SafePosition(_target.Standing) && trip.CanPlant)
                GetComponent<FertilizerBehavior>().PlantNext(trip.Ground);
            return Finish();
        }
        if (!float.IsFinite(hours) || hours < 0) throw new ArgumentOutOfRangeException(nameof(hours));
        _elapsedHours += hours;
        if (_elapsedHours > 4 || !CurrentJob || !_field.Ready) return Finish();
        if (Phase == FertilizerJobPhase.Ready)
            return AtTarget(_target!) && _target!.Sowing is not { CanPlant: false } ? ExecutorStatus.Running : Finish();
        if (_launchApproach && !BeginApproach()) return Finish();
        if (!_walk.RefreshIfNeeded()) return RerouteOrFinish();
        var status = _walk.Tick(hours);
        if (status == ExecutorStatus.Running) return status;
        if (status == ExecutorStatus.Failure) return Finish();
        if (_route.Via.HasValue) return ContinueApproach();
        if (!_field.SafePosition(_navigator.CurrentAccessOrPosition())) return Finish();
        if (!(Phase == FertilizerJobPhase.Approaching ? AtTarget(_target!) : At(_destination))) return Finish();
        _walk.Stop();
        if (Phase == FertilizerJobPhase.Fetching)
        {
            if (!SourceValid() || !SourceAccesses().Any(At)) return Finish();
            if (!_satchel.TryPickup(_source!, _reserver, () =>
            {
                if (!CurrentJob) throw new InvalidOperationException("Fertilizer employment or target changed during pickup.");
                Phase = FertilizerJobPhase.Approaching;
                _launchApproach = true;
            })) return Finish();
        }
        else
        {
            if (_target?.Sowing is { CanPlant: false }) return Finish();
            _resources.TransferInventory(() => Phase = FertilizerJobPhase.Ready);
        }
        return ExecutorStatus.Running;
    }
    internal bool TryPrepareApplication(out FireSimAshApplicationInput input,
        out Action<FireSimAshApplicationReceipt> accepted, out Action<FireSimAshApplicationReceipt> rejected)
    {
        input = default; accepted = null!; rejected = null!;
        if (Phase != FertilizerJobPhase.Ready || !_manager.IsRunningExecutor<FertilizerExecutor>() ||
            !CurrentJob || !NoReservations || !_satchel.Loaded || !_field.TryObserve(out var observation) ||
            !_target!.Matches(observation) || _target.Sowing is { CanPlant: false } || !AtTarget(_target) || !_field.SafePosition(_target.Standing)) return false;
        input = new(_target.CellIndex, _target.Limit);
        PrepareReceipts(_target, out accepted, out rejected);
        return true;
    }

    private void PrepareReceipts(FertilizerJobTarget target, out Action<FireSimAshApplicationReceipt> accepted,
        out Action<FireSimAshApplicationReceipt> rejected)
    {
        accepted = receipt =>
        {
            RequirePreparedActor(target);
            if (!CurrentJob || !ReferenceEquals(_target, target) || !AtTarget(target) || !NoReservations)
                throw new InvalidOperationException("Fertilizer job changed before consumption.");
            _satchel.ConsumeCommittedUnit(() =>
            {
                RequirePreparedActor(target);
                if (!CurrentJob || !ReferenceEquals(_target, target) || !AtTarget(target) || !NoReservations)
                    throw new InvalidOperationException("Fertilizer job changed during consumption.");
                _order?.Complete();
                Complete(receipt.Outcome);
            });
        };
        rejected = receipt =>
        {
            RequirePreparedActor(target);
            Complete(receipt.Outcome);
        };
    }

    private void RequirePreparedActor(FertilizerJobTarget target)
    {
        if (_exited || Phase != FertilizerJobPhase.Ready || !_manager.IsRunningExecutor<FertilizerExecutor>() ||
            !ReferenceEquals(_target, target))
            throw new InvalidOperationException("Fertilizer disposition lost its prepared actor.");
    }
    private void Complete(FireSimAshApplicationOutcome outcome) { LastOutcome = outcome; Phase = FertilizerJobPhase.Ending; }
    private void ReleaseSource()
    {
        var r = _reserver.StockReservation;
        if (_source is not null && ReferenceEquals(r.Inventory, _source) && r.FixedAmount && !r.ConsumeGood &&
            r.GoodAmount.GoodId == FertilizerSatchelStock.GoodId && r.GoodAmount.Amount == 1) _reserver.UnreserveStock();
    }
    private ExecutorStatus Finish()
    {
        _resources.TransferInventory(() =>
        {
            Phase = FertilizerJobPhase.Ending;
            _walk.Stop();
            ReleaseSource();
            Phase = FertilizerJobPhase.Idle;
            if (Planting) _order?.Report(FertilizerProgress.Blocked);
            _order?.Dispose();
            _order = null;
            ReleaseSavedPlot();
            _target?.Sowing?.Release();
            _target = null;
            _route = default;
            _source = null;
            _restored = false;
            _savedOrderCell = null;
            _launchApproach = false;
            if (!_exited) _walk.ReleasePause();
        });
        return ExecutorStatus.Success;
    }
    private void OnDied(object sender, EventArgs args) => Exit();
    private void Exit()
    {
        if (_exited) return;
        _exited = true;
        try { Finish(); }
        catch (Exception error)
        {
            _resources.InvalidateAfterLifecycleFailure();
            try { _warn($"wildfire_fertilizer_job_lifecycle operation=release_source error={error}"); } catch { }
        }
    }
    public void DeleteEntity()
    {
        if (_disposed) return;
        _disposed = true;
        try { Exit(); }
        finally { _character.Died -= OnDied; _walk.Dispose(); _resources.Unregister(this); }
    }
    public void Save(IEntitySaver saver)
    {
        _resources.ThrowIfSaveUnsafe();
        var state = saver.GetComponent(Key);
        state.Set(PhaseKey, (int)Phase);
        if (Phase is FertilizerJobPhase.Approaching or FertilizerJobPhase.Ready)
        {
            // Preserve a legacy save without a key until the worker gets a turn.
            // Explicitly cancelled work must never infer an unrelated destination.
            if (!_restored) state.Set(OrderCellKey, _order?.IsCurrent == true ? _target!.CellIndex : -1);
            else if (_savedOrderCell is int cell) state.Set(OrderCellKey, cell);
        }
        if (_source is not null && _source) state.Set(SourceKey, _source, _references.Of<Inventory>());
    }
    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        int phase = state.Get(PhaseKey);
        if (phase is < 0 or > (int)FertilizerJobPhase.Ending) throw new InvalidOperationException("Invalid fertilizer job phase.");
        Phase = (FertilizerJobPhase)phase;
        _source = null;
        if (state.Has(SourceKey)) state.GetObsoletable(SourceKey, _references.Of<Inventory>(), out _source);
        _target = null;
        _savedOrderCell = state.Has(OrderCellKey) ? state.Get(OrderCellKey) : null;
        _restored = Phase != FertilizerJobPhase.Idle;
    }
}
