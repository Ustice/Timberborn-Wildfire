using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Buildings;
using Timberborn.Navigation;
using Timberborn.WorkSystem;
using Timberborn.EnterableSystem;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

public sealed record WildfireFireBellSpec : ComponentSpec;

/// <summary>The bell's dedicated keeper is separate from borrowed community workers.</summary>
public sealed class FireBellStation : BaseComponent, IAwakableComponent, IFinishedStateListener
{
    public const int ResponseRange = 16;
    public const int BrigadeLimit = 3;
    public Workplace Workplace { get; private set; } = null!;
    public Accessible Access { get; private set; } = null!;
    public bool Finished { get; private set; }
    public bool Operational => Finished && ResponseWorkplace.Available(Workplace);
    public bool HasKeeper => Operational && Workplace.AssignedWorkers.Any(worker =>
        worker.Employed && ReferenceEquals(worker.Workplace, Workplace) &&
        worker.GetComponent<WorkerWorkingHours>().AreWorkingHours &&
        ReferenceEquals(worker.GetComponent<Enterer>().CurrentBuilding, GetComponent<Enterable>()));
    public string ResponseStatus { get; internal set; } = "Waiting for keeper";

    public void Awake()
    {
        Workplace = GetComponent<Workplace>();
        Access = GetComponent<BuildingAccessible>().Accessible;
    }

    public void OnEnterFinishedState() => Finished = true;
    public void OnExitFinishedState() => Finished = false;
}
