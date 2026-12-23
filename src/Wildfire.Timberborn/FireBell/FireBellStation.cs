using Timberborn.DuplicationSystem;
using Wildfire.Timberborn.FireSafety;
using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Buildings;
using Timberborn.Navigation;
using Timberborn.InventorySystem;
using Timberborn.WorkSystem;
using Timberborn.EnterableSystem;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

public sealed record WildfireFireBellSpec : ComponentSpec;

/// <summary>The bell's dedicated keeper is separate from borrowed community workers.</summary>
public sealed class FireBellStation : BaseComponent, IAwakableComponent, IFinishedStateListener, IPersistentEntity, IDuplicable<FireBellStation>
{
    public FireBellStation(FireBellMobilization mobilization) => Mobilization = mobilization;
    internal FireBellMobilization Mobilization { get; }
    private static readonly ComponentKey Key = new("Wildfire.FireBell");
    private static readonly PropertyKey<bool> BackupKey = new("AllowTankWater");
    internal bool AllowTankWater { get; set; }

    public void DuplicateFrom(FireBellStation source) => AllowTankWater = source.AllowTankWater;

    public void Save(IEntitySaver saver) => saver.GetComponent(Key).Set(BackupKey, AllowTankWater);

    public void Load(IEntityLoader loader) =>
        AllowTankWater = loader.TryGetComponent(Key, out var state) && state.Has(BackupKey) && state.Get(BackupKey);

    public const int ResponseRange = 16;
    public const int BrigadeLimit = 3;
    internal BlockedApproach? Obstruction { get; set; }
    public Workplace Workplace { get; private set; } = null!;
    public Accessible Access { get; private set; } = null!;
    public Inventory Returns { get; internal set; } = null!;
    public bool Finished { get; private set; }
    public bool Operational => Finished && ResponseWorkplace.PostAvailable(Workplace);
    internal bool Covers(UnityEngine.Vector3 origin) => Access.Accesses.Count > 0 &&
        (origin - Access.Accesses[0]).sqrMagnitude <= ResponseRange * ResponseRange;

    public bool HasKeeper => KeeperIssue is null;

    // Some workers ignore district hours. Use the same eligibility check
    // for the panel, dispatch and cancellation.
    internal BellStandby? KeeperIssue
    {
        get
        {
            if (!Operational) return BellStandby.NoKeeper;
            var issue = BellStandby.NoKeeper;
            foreach (var worker in Workplace.AssignedWorkers)
            {
                if (!worker.Employed || !ReferenceEquals(worker.Workplace, Workplace)) continue;
                var current = KeeperIssueFor(worker);
                if (current is null) return null;
                if (issue != BellStandby.AwaitingKeeper) issue = current.Value;
            }
            return issue;
        }
    }

    // Assignment alone does not mean a worker has arrived. The selected
    // keeper and the station use the same shift and entrance observations.
    internal BellStandby? KeeperIssueFor(Worker worker)
    {
        if (!worker.GetComponent<WorkerWorkingHours>().AreWorkingHours) return BellStandby.OffDuty;
        return ReferenceEquals(worker.GetComponent<Enterer>().CurrentBuilding, GetComponent<Enterable>())
            ? null : BellStandby.AwaitingKeeper;
    }

    internal BellStandby Standby { get; set; }
    // Transient survey order. No trip, worker or water is reserved here.
    internal int FirstWorkplace { get; set; }
    internal long LastRotation { get; set; } = -1;
    // Navigation is per volunteer. Two workers can have different safe
    // banks and tank entrances, even when both work at the same shop.
    private Dictionary<(Guid Worker, bool Tank), VolunteerRoutes>? _searches;

    private Dictionary<Guid, FireTargetSearch>? _targets;

    internal FireTargetSearch TargetSearch(Guid worker)
    {
        _targets ??= new();
        if (!_targets.TryGetValue(worker, out var search))
            _targets.Add(worker, search = new());
        return search;
    }

    internal VolunteerRoutes Routes(Guid worker, VolunteerAim target, bool tank)
    {
        if (!target.Obstruction.HasValue)
        {
            ClearSearch(worker);
            return new();
        }
        _searches ??= new();
        if (!_searches.TryGetValue((worker, tank), out var routes))
            _searches.Add((worker, tank), routes = new());
        return routes;
    }

    internal void ClearSearch(Guid worker)
    {
        _searches?.Remove((worker, false));
        _searches?.Remove((worker, true));
    }

    internal int NextBlockedVolunteer { get; set; }
    internal int AlarmCell { get; set; } = -1;

    public void Awake()
    {
        Workplace = GetComponent<Workplace>();
        Access = GetComponent<BuildingAccessible>().Accessible;
    }

    // Only a selected bell or one recruiting for a fire needs the district
    // count. Share the reading until the next survey. Coverage reviews and
    // actual water offers must still check live permission independently.
    private BrigadeStaffing? _staffing;
    internal BrigadeStaffing Staffing => _staffing ??= Mobilization.ReadStaffing(this);

    internal void BeginSurvey()
    {
        if (AlarmCell < 0)
        {
            _targets = null;
            _searches = null;
        }
        _staffing = null;
        AlarmCell = -1;
        Obstruction = null;
    }

    public void OnEnterFinishedState()
    {
        Returns.Enable();
        Finished = true;
        Mobilization.Roster.Bells.Register(GetComponent<EntityComponent>().EntityId, this);
    }

    public void OnExitFinishedState()
    {
        _targets = null;
        _searches = null;
        Finished = false;
        Returns.Disable();
        Mobilization.Roster.Bells.Remove(GetComponent<EntityComponent>().EntityId, this);
    }
}
