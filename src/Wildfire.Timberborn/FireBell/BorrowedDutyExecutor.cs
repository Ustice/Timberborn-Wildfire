using Wildfire.Timberborn.FireSafety;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.CharacterNavigation;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Borrowed-duty trips and return-only recovery observe employment without changing it.</summary>
public sealed partial class BorrowedDutyExecutor : BaseComponent, IExecutor, IAwakableComponent, IPostInitializableEntity, IDeletableEntity
{
    private readonly FireBellRoster _roster;
    private readonly FireSafetyField _field;
    private readonly NativeResourceCoordinator _resources;
    private readonly ReferenceSerializer _references;
    private readonly INavigationService _navigation;

    // All three walks can be Returning. The job determines whether to
    // finish a point walk, go home empty or deposit unused water.
    private enum WaterDuty { None, Brigade, Recovery }
    private WaterDuty _waterDuty;
    internal bool OnWaterTrip => _waterDuty == WaterDuty.Brigade;
    internal bool RecoveringWater => _waterDuty == WaterDuty.Recovery;

    private readonly BorrowedDutyProgress _progress = new();
    private Worker _worker = null!;
    private Citizen _citizen = null!;
    private WorkerWorkingHours _hours = null!;
    private WorkRefuser _refuser = null!;
    private GoodCarrier _carrier = null!;
    private GoodReserver _reserver = null!;
    private WardenEquipment _equipment = null!;
    private Mortal _mortal = null!;
    private NeedManager _needs = null!;
    private BehaviorManager _manager = null!;
    private TimberbornFireWalk _movement = null!;
    private Navigator _navigator = null!;
    private Workplace? _donor;
    private Vector3 _origin, _point, _destination;
    private bool _restored;
    public BorrowedDutyPhase Phase => _progress.Phase;
    public bool CancellationRequested => _progress.CancellationRequested;
    internal float ElapsedHours => _progress.Hours;
    public bool NativeExecutionOwned => _manager is not null && _manager.IsRunningExecutor<BorrowedDutyExecutor>();
    private EntityComponent _entity = null!;
    public Guid EntityId => _entity.EntityId;
    public BorrowedDutyExecutor(FireSafetyField field, NativeResourceCoordinator resources,
        ReferenceSerializer references, INavigationService navigation, FireBellRoster roster)
    {
        _roster = roster;
        _field = field;
        _resources = resources;
        _references = references;
        _navigation = navigation;
    }

    public void Awake()
    {
        _entity = GetComponent<EntityComponent>();
        _returnBehavior = GetComponent<BorrowedDutyBehavior>();
        _worker = GetComponent<Worker>(); _citizen = GetComponent<Citizen>();
        _hours = GetComponent<WorkerWorkingHours>(); _refuser = GetComponent<WorkRefuser>();
        _carrier = GetComponent<GoodCarrier>(); _reserver = GetComponent<GoodReserver>();
        _equipment = GetComponent<WardenEquipment>(); _mortal = GetComponent<Mortal>();
        _needs = GetComponent<NeedManager>(); _manager = GetComponent<BehaviorManager>();
        _movement = TimberbornFireWalk.Create(this, _field, _progress.WalkMode);
        _navigator = GetComponent<Navigator>();
        _resources.Register((INativeWaterApplicationProducer)this);
    }

    private bool EmployedAt(Workplace workplace) =>
        _worker.Employed && ReferenceEquals(_worker.Workplace, workplace);

    private bool OnDutyAt(Workplace workplace) =>
        ResponseWorkplace.Available(workplace) && EmployedAt(workplace) && _hours.AreWorkingHours && !_refuser.RefusesWork;

    internal bool HasReservations => WorkerReservations.HasAny(_reserver);

    private bool HasDutyConflict => _needs.AnyNeedIsInCriticalState() || _carrier.IsCarrying || HasReservations;

    private bool InDonorDistrict(Workplace donor) =>
        _citizen.HasAssignedDistrict && donor.GetComponent<DistrictBuilding>() is { } district &&
        ReferenceEquals(district.District, _citizen.AssignedDistrict);

    // A busy employee may keep a workplace offer while finishing ordinary work.
    internal bool CanReceiveWaterOffer(Workplace donor) =>
        _entity && _entity.Initialized && !_entity.Deleted && Phase == BorrowedDutyPhase.Idle &&
        EmployedAt(donor) && _equipment.Inventory.Enabled && _equipment.Inventory.IsEmpty &&
        ReadOfferEligibility(donor).CanReceiveOffer;

    // Read again at acceptance, including after binding the return inventory.
    // A new trip requires empty hands, no reservations and no running executor.
    private bool CanStartDuty(Workplace donor)
    {
        if (!_field.Ready || !ResponseWorkplace.Available(donor) || donor.GetComponent<WardenStation>() is not null)
            return false;

        var worker = ReadOfferEligibility(donor) with
        {
            CarriesGoods = _carrier.IsCarrying,
            HasReservation = HasReservations,
            HasRunningExecutor = _manager.IsRunningExecutor<IExecutor>()
        };
        return worker.CanJoin;
    }

    private BorrowedDutyEligibility ReadOfferEligibility(Workplace donor) => new()
    {
        EmployedAtDonor = EmployedAt(donor),
        SameDistrict = InDonorDistrict(donor),
        DuringWorkHours = _hours.AreWorkingHours,
        RefusesWork = _refuser.RefusesWork,
        CriticalNeed = _needs.AnyNeedIsInCriticalState(),
        Mortal = _mortal.Dead || _mortal.ShouldDie,
        HoldsResponseWater = _equipment.Loaded,
        ResourceStateUnsafe = _resources.IsIndeterminate
    };

    // A roster can still list a worker who has taken a trip from another
    // workplace. The trip remembers who lent the worker, even during recall.
    internal void RecallFrom(Workplace workplace)
    {
        if (ReferenceEquals(_donor, workplace)) RequestCancel();
    }

    public void RequestCancel() { if (Phase != BorrowedDutyPhase.Idle) _progress.RequestCancel(); }

    public ExecutorStatus Tick(float hours)
    {
        if (Phase == BorrowedDutyPhase.Idle) return ExecutorStatus.Success;
        if (!_manager.IsRunningExecutor<BorrowedDutyExecutor>()) throw new InvalidOperationException("Borrowed duty does not own native movement.");
        return _waterDuty switch
        {
            WaterDuty.Brigade => TickWater(hours),
            WaterDuty.Recovery => TickReturn(hours),
            WaterDuty.None => TickPoint(hours),
            _ => throw new InvalidOperationException("Unknown borrowed duty.")
        };
    }

    private bool Launch(Vector3 destination)
    {
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), destination, _progress.WalkMode() == FireWalkMode.Escape)) return false;
        _destination = destination;
        return _movement.Launch(destination);
    }

    public void DeleteEntity()
    {
        try { if (RecoveringWater) FinishReturn(dying: true); }
        finally
        {
            _movement.Dispose();
            _resources.Unregister((INativeWaterApplicationProducer)this);
        }
    }
}
