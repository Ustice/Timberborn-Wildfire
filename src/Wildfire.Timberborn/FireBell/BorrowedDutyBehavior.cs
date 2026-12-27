using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.Persistence;
using Timberborn.TimeSystem;
using Timberborn.WorldPersistence;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

/// <summary>Borrowed labor and return-only recovery never count as the donor's productive job.</summary>
public sealed class BorrowedDutyBehavior : RootBehavior, IPersistentEntity, IAwakableComponent, IPostInitializableEntity
{
    private static readonly ComponentKey Key = new("Wildfire.BorrowedReturn");
    private static readonly PropertyKey<int> Version = new("Version");
    private static readonly PropertyKey<bool> Assigned = new("Assigned");
    private static readonly PropertyKey<bool> WardenTank = new("WardenTank");
    private static readonly PropertyKey<Inventory> Destination = new("Destination");
    private readonly NativeResourceCoordinator _resources;
    private readonly ReferenceSerializer _references;
    private readonly IDayNightCycle _clock;
    private BehaviorManager _manager = null!;
    private BorrowedDutyExecutor _executor = null!;
    private WardenEquipment _equipment = null!;
    private bool _initialized;
    private float _retryAfterDay;

    // The assignment outlives the walk and can outlive its store. A missing
    // destination still leaves a bucket or a Warden tank to return.
    private readonly record struct ReturnAssignment(Inventory? Destination, bool WardenTank);
    private ReturnAssignment? _assignment;
    private WardenExecutor? _standbyWarden;
    internal bool ReturnAssigned => _assignment.HasValue;
    internal bool ReturningTank => _assignment is { WardenTank: true };
    internal bool ReturningBucket => _assignment is { WardenTank: false };
    internal Inventory? ReturnDestination => _assignment?.Destination;

    // A past obstruction explains this bucket only. After a reload the
    // inventory and destination remain authoritative, but the cause is unknown.
    internal BlockedThrow? Turnback { get; set; }
    // The panel can refresh after dismissal while the game is still paused.
    internal bool DismissedWithTank => _standbyWarden is { HasStation: false };
    internal bool WearingTank => ReturningTank && _executor.CarriesTank && _executor.NativeExecutionOwned;
    public string? UnsupportedReason { get; private set; }
    internal bool RecoveryReady => ReturnAssigned && RecoveryPrepared;
    internal bool RecoveryReadyFor(Inventory? destination) =>
        ReturningBucket && ReferenceEquals(ReturnDestination, destination) && RecoveryPrepared;

    internal bool RecoveryPrepared
    {
        get
        {
            if (!_initialized) return false;
            try { return AdultRecoveryOrder.Water(_manager).IsInstalled(this); }
            catch (Exception exception) { UnsupportedReason = exception.Message; return false; }
        }
    }

    public BorrowedDutyBehavior(NativeResourceCoordinator resources, ReferenceSerializer references, IDayNightCycle clock)
    { _resources = resources; _references = references; _clock = clock; }
    public void Awake()
    {
        _manager = GetComponent<BehaviorManager>();
        _executor = GetComponent<BorrowedDutyExecutor>();
        _equipment = GetComponent<WardenEquipment>();
    }

    public void PostInitializeEntity()
    {
        _initialized = true;
        if (ReturnAssigned || _standbyWarden is not null) InstallReturn();
    }

    // A full station can leave a tank on an idle employee. Install the root
    // now, outside Decide. A later dismissal has no further Warden tick.
    internal void RetainWardenTank(WardenExecutor warden)
    {
        if (ReturnAssigned) return;
        _standbyWarden = warden;
        if (_initialized) InstallReturn();
    }

    internal void AdoptWardenWater()
    {
        if (TryAssignTank() && _initialized) InstallReturn();
    }

    private bool TryAssignTank()
    {
        if (ReturnAssigned || _executor.Phase != BorrowedDutyPhase.Idle ||
            !HasReturnWater(_equipment.Inventory)) return false;
        _assignment = new ReturnAssignment(null, WardenTank: true);
        return true;
    }

    private void InstallReturn()
    {
        try { AdultRecoveryOrder.Water(_manager).Install(this); UnsupportedReason = null; }
        catch (Exception exception) { UnsupportedReason = exception.Message; }
    }
    // Admission prepares employees outside native root enumeration. An unassigned root stays inert.
    internal void PrepareRecovery()
    {
        if (!_initialized) throw new InvalidOperationException("Borrowed recovery preparation requires an initialized actor.");
        AdultRecoveryOrder.Water(_manager).RequireInstallable(this);
        _resources.TransferInventory(() => AdultRecoveryOrder.Water(_manager).Install(this));
    }
    // Called during workplace arbitration: never change the list currently enumerated by BehaviorManager.
    internal void BindReturn(Inventory destination)
    {
        if (!_initialized || !destination || ReferenceEquals(destination, _equipment.Inventory) ||
            _manager.IsRunningExecutor<IExecutor>() || _executor.HasReservations || !RecoveryPrepared)
            throw new InvalidOperationException("Borrowed return binding requires a prepared idle actor and destination.");
        _resources.TransferInventory(() =>
        {
            if (!RecoveryPrepared) throw new InvalidOperationException("Prepared borrowed recovery order changed before binding.");
            _assignment = new ReturnAssignment(destination, WardenTank: false);
        });
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        if (DismissedWithTank)
        {
            _standbyWarden = null;
            TryAssignTank();
        }
        if (!RecoveryReady || !HasReturnWater(_equipment.Inventory) || _clock.PartialDayNumber < _retryAfterDay ||
            _manager.IsRunningExecutor<IExecutor>()) return Decision.ReleaseNow();
        Defer();
        return _executor.TryRecoverWater() ? Decision.ReleaseWhenFinished(_executor) : Decision.ReleaseNow();
    }

    internal bool TryReplaceReturnDestination(Inventory? expected, Inventory replacement)
    {
        bool CanReplace() => ReferenceEquals(ReturnDestination, expected) && RecoveryReady &&
            !_manager.IsRunningExecutor<IExecutor>() && _executor.Phase == BorrowedDutyPhase.Idle &&
            !_executor.HasReservations && HasReturnWater(_equipment.Inventory);
        if (!CanReplace() || !replacement || ReferenceEquals(replacement, _equipment.Inventory)) return false;
        bool replaced = false;
        _resources.TransferInventory(() =>
        {
            if (!CanReplace() || !replacement || _assignment is not { } current) return;
            _assignment = current with { Destination = replacement };
            replaced = true;
        });
        return replaced;
    }

    internal static bool HasReturnWater(Inventory inventory) =>
        inventory.Enabled && WardenEquipmentReturnStock.HasUnit(inventory);

    internal void Defer() => _retryAfterDay = _clock.PartialDayNumber + .1f / 24f;
    internal void Returned()
    {
        _standbyWarden = null;
        Turnback = null;
        _assignment = null;
    }

    internal Decision Own(BorrowedDutyExecutor executor)
    {
        var decision = Decision.ReleaseWhenFinished(executor);
        return Decision.TransferNow(this, in decision);
    }

    public void Save(IEntitySaver saver)
    {
        _resources.ThrowIfSaveUnsafe();
        var state = saver.GetComponent(Key);
        state.Set(Version, 1);
        state.Set(Assigned, ReturnAssigned);
        if (_assignment is not { } job) return;
        if (job.WardenTank) state.Set(WardenTank, true);
        if (job.Destination is { } store && store)
            state.Set(Destination, store, _references.Of<Inventory>());
    }

    public void Load(IEntityLoader loader)
    {
        Returned();
        if (!loader.TryGetComponent(Key, out var state)) return;
        if (state.Get(Version) != 1) throw new InvalidOperationException("Unsupported borrowed return binding.");
        if (!state.Get(Assigned)) return;
        bool tank = state.Has(WardenTank) && state.Get(WardenTank);
        Inventory? destination = null;
        if (state.Has(Destination))
            state.GetObsoletable(Destination, _references.Of<Inventory>(), out destination);
        RestoreReturn(destination, tank);
    }

    // Load restores the binding alone. PostInitializeEntity installs its root.
    internal void RestoreReturn(Inventory? destination, bool wardenTank) =>
        _assignment = new ReturnAssignment(destination, wardenTank);
}
