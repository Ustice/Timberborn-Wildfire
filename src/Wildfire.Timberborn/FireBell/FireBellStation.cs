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
public sealed class FireBellStation : BaseComponent, IAwakableComponent, IFinishedStateListener, IPersistentEntity
{
    public FireBellStation(FireBellMobilization mobilization) => Mobilization = mobilization;
    internal FireBellMobilization Mobilization { get; }
    private static readonly ComponentKey Key = new("Wildfire.FireBell");
    private static readonly PropertyKey<bool> BackupKey = new("AllowTankWater");
    internal bool AllowTankWater { get; set; }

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
    public bool Operational => Finished && ResponseWorkplace.Available(Workplace);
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
                if (!worker.GetComponent<WorkerWorkingHours>().AreWorkingHours)
                {
                    if (issue == BellStandby.NoKeeper) issue = BellStandby.OffDuty;
                    continue;
                }
                if (ReferenceEquals(worker.GetComponent<Enterer>().CurrentBuilding, GetComponent<Enterable>()))
                    return null;
                issue = BellStandby.AwaitingKeeper;
            }
            return issue;
        }
    }

    internal BellStandby Standby { get; set; }
    // Rotate the extra shoreline check without holding workers across refreshes.
    internal int NextBlockedVolunteer { get; set; }
    internal int AlarmCell { get; set; } = -1;

    public void Awake()
    {
        Workplace = GetComponent<Workplace>();
        Access = GetComponent<BuildingAccessible>().Accessible;
    }

    internal int ParticipatingWorkplaces { get; set; }
    public void OnEnterFinishedState()
    {
        Returns.Enable();
        Finished = true;
        Mobilization.Roster.Bells.Register(GetComponent<EntityComponent>().EntityId, this);
    }

    public void OnExitFinishedState()
    {
        Finished = false;
        Returns.Disable();
        Mobilization.Roster.Bells.Remove(GetComponent<EntityComponent>().EntityId, this);
    }
}
