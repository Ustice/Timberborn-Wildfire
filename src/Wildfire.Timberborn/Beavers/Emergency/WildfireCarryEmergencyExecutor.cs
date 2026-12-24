using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.EntitySystem;
using Timberborn.Navigation;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Beavers.Emergency;

/// <summary>Development-only ownership of one native loaded carrying walk. Never owns goods or reservations.</summary>
public sealed class WildfireCarryEmergencyExecutor : BaseComponent, IExecutor, IAwakableComponent,
    IInitializableEntity, IPostLoadableEntity, IDeletableEntity
{
    private static readonly ComponentKey Key = new("Wildfire.CarryEmergency");
    private static readonly PropertyKey<int> VersionKey = new("Version");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<int> ReasonKey = new("Reason");
    private static readonly PropertyKey<float> HoursKey = new("Hours");
    private readonly NativeResourceCoordinator _resources;
    private readonly CarryEmergencySession _session;
    private readonly FireSafetyField _field;
    private readonly INavigationService _navigation;
    private readonly CarryEmergencyState _state = new();
    private CarryEmergencyWalk? _walk;

    internal bool Ready { get; private set; }
    internal CarryEmergencyState State => _state;

    public CarryEmergencyPhase Phase => _state.Phase;
    public string Status => _session.Safety.IsPoisoned ? "Carrying emergency stopped; reload last good save" :
        _state.Reason switch
        {
            CarryEmergencyReason.Escaping => "Escaping fire with carried goods",
            CarryEmergencyReason.NoEscape => "Trapped with carried goods; no safe escape",
            CarryEmergencyReason.AwaitingField => "Carrying emergency waiting for fire observations",
            CarryEmergencyReason.AwaitingDelivery => "Stranded while carrying; destination or route unsafe",
            CarryEmergencyReason.CriticalNeeds => "Stranded while carrying; critical needs blocked (development prototype)",
            CarryEmergencyReason.ControlRequested => "Player control overrides carrying emergency",
            _ => "Native carrying behavior"
        };

    public WildfireCarryEmergencyExecutor(CarryEmergencySession session, FireSafetyField field,
        INavigationService navigation, NativeResourceCoordinator resources)
    { _session = session; _field = field; _navigation = navigation; _resources = resources; }

    // Registration preserves the native executor name on every adult. Ordinary
    // deliveries need neither an emergency walker nor a path-change listener.
    public void Awake()
    {
        if (_session.AdmissionsEnabled) WatchPaths();
    }

    private CarryEmergencyWalk WatchPaths()
    {
        _session.Access.VerifyExecutorIdentity(GetComponentsAllocating<IExecutor>(), this);
        return _walk ??= new(this, _session, _field, _navigation, _resources);
    }

    public void InitializeEntity() => Ready = true;
    public void PostLoadEntity() => Ready = true;
    public void DeleteEntity() => _walk?.Dispose();
    public void BeforeBehaviorTick() => _walk?.BeforeBehaviorTick();

    public ExecutorStatus Tick(float deltaTimeInHours)
    {
        if (_session.Safety.IsPoisoned) return ExecutorStatus.Running;
        _state.Advance(deltaTimeInHours);
        return ExecutorStatus.Running;
    }

    public void Save(IEntitySaver saver)
    {
        _session.Safety.ThrowIfSaveUnsafe();
        if (!_state.Active || _walk is not { OwnsExecution: true })
            throw new InvalidOperationException("Emergency save does not match native carrying ownership.");
        var state = saver.GetComponent(Key);
        state.Set(VersionKey, 1);
        state.Set(PhaseKey, (int)_state.Phase);
        state.Set(ReasonKey, (int)_state.Reason);
        state.Set(HoursKey, _state.Hours);
    }

    public void Load(IEntityLoader loader)
    {
        var walk = WatchPaths(); // An existing owner needs the guard even with admissions off.
        var state = loader.GetComponent(Key);
        _state.Restore(state.Get(VersionKey), state.Get(PhaseKey), state.Get(ReasonKey), state.Get(HoursKey));
        walk.RequireReplan(); // First owned tick stops/replans after native entity loading settles.
        // Native GoodReserver.PostLoadEntity restores or invalidates its own reservations.
        // No movement is allowed until ordinary ticks begin after all entity post-load work.
    }
}
