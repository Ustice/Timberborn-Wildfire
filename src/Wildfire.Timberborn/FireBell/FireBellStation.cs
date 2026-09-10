using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Buildings;
using Timberborn.Navigation;
using Timberborn.WorkSystem;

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
    public bool Operational => Finished && Workplace.Enabled;

    public void Awake()
    {
        Workplace = GetComponent<Workplace>();
        Access = GetComponent<BuildingAccessible>().Accessible;
    }

    public void OnEnterFinishedState() => Finished = true;
    public void OnExitFinishedState() => Finished = false;
}
