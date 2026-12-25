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
using Timberborn.Persistence;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Borrowed-duty trips and return-only recovery observe employment without changing it.</summary>
public sealed partial class BorrowedDutyExecutor : BaseComponent, IExecutor, IAwakableComponent, IPostInitializableEntity, IDeletableEntity
{
    private static readonly ComponentKey Key = new("Wildfire.BorrowedDutyExecutor");
    private static readonly PropertyKey<int> VersionKey = new("Version");
    private static readonly PropertyKey<Inventory> ReturnInventoryKey = new("ReturnInventory");
    private static readonly PropertyKey<bool> WaterIntentKey = new("WaterSortie");
    private static readonly PropertyKey<bool> ReturnOnlyKey = new("ReturnOnly");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<float> HoursKey = new("Hours");
    private static readonly PropertyKey<bool> CancelKey = new("Cancel");
    private static readonly PropertyKey<Workplace> DonorKey = new("Donor");
    private static readonly PropertyKey<Vector3> OriginKey = new("Origin");
    private static readonly PropertyKey<Vector3> PointKey = new("Point");
    private static readonly PropertyKey<Vector3> DestinationKey = new("Destination");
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
    private bool RecoveringWater => _waterDuty == WaterDuty.Recovery;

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
        _movement = TimberbornFireWalk.Create(this, _field, () => Phase switch
        {
            BorrowedDutyPhase.Outbound or BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.ApproachingFire => FireWalkMode.Outbound,
            BorrowedDutyPhase.Returning => FireWalkMode.Escape,
            _ => FireWalkMode.Ignore
        });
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
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), destination, Phase == BorrowedDutyPhase.Returning)) return false;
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

    public void Save(IEntitySaver saver)
    {
        if (_waterDuty != WaterDuty.None) _resources.ThrowIfSaveUnsafe();
        var state = saver.GetComponent(Key);
        state.Set(VersionKey, 3);
        SaveDelivery(state);
        state.Set(WaterIntentKey, OnWaterTrip);
        state.Set(ReturnOnlyKey, RecoveringWater);
        if (RecoveringWater && _returnInventory is not null && _returnInventory)
            state.Set(ReturnInventoryKey, _returnInventory, _references.Of<Inventory>());
        state.Set(PhaseKey, (int)Phase); state.Set(HoursKey, _progress.Hours); state.Set(CancelKey, _progress.CancellationRequested);
        if (_donor is not null && _donor) state.Set(DonorKey, _donor, _references.Of<Workplace>());
        state.Set(OriginKey, _origin); state.Set(PointKey, _point); state.Set(DestinationKey, _destination);
    }

    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        bool versioned = state.Has(VersionKey);
        int version = versioned ? state.Get(VersionKey) : 1;
        if (versioned && version is not (2 or 3))
            throw new InvalidOperationException("Unsupported borrowed executor version.");
        RestoreDuty(state.Get(PhaseKey), state.Get(HoursKey), state.Get(CancelKey),
            waterSortie: version >= 3 && state.Get(WaterIntentKey),
            returnOnly: version >= 2 && state.Get(ReturnOnlyKey));
        _waterTrip = null; _waterRoutePending = false;
        _returnInventory = null;
        _returnRoute = default;
        if (RecoveringWater && state.Has(ReturnInventoryKey))
            state.GetObsoletable(ReturnInventoryKey, _references.Of<Inventory>(), out _returnInventory);
        if (state.Has(DonorKey)) state.GetObsoletable(DonorKey, _references.Of<Workplace>(), out _donor);
        _origin = state.Get(OriginKey); _point = state.Get(PointKey); _destination = state.Get(DestinationKey);
        LoadDelivery(state);
        _restored = Phase != BorrowedDutyPhase.Idle;
        // No movement or employment changes during Load; the first owned Tick replans.
    }

    // Keep the two historical flags at the save boundary. An older point
    // walk must never acquire a bucket by loading a newer phase number.
    internal void RestoreDuty(int phase, float hours, bool cancel, bool waterSortie, bool returnOnly)
    {
        var savedPhase = (BorrowedDutyPhase)phase;
        var duty = (waterSortie, returnOnly) switch
        {
            (false, false) when savedPhase is BorrowedDutyPhase.Idle or BorrowedDutyPhase.Outbound or
                BorrowedDutyPhase.AtPoint or BorrowedDutyPhase.Returning => WaterDuty.None,
            (true, false) when savedPhase is BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit or
                BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication or
                BorrowedDutyPhase.Returning => WaterDuty.Brigade,
            (false, true) when savedPhase == BorrowedDutyPhase.Returning => WaterDuty.Recovery,
            _ => throw new InvalidOperationException("Saved borrowed duty does not match its phase.")
        };
        _progress.Restore(phase, hours, cancel);
        _waterDuty = duty;
    }
}
