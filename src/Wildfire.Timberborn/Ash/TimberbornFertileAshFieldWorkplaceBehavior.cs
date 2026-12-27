using Timberborn.BuildingsNavigation;
using Timberborn.Yielding;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.EnterableSystem;
using Timberborn.Gathering;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.WorkSystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Ash;

public sealed partial class TimberbornFertileAshFieldWorkplaceBehavior : WorkplaceBehavior, IAwakableComponent, IUpdatableComponent
{
    private readonly TimberbornFireRuntime _runtime;
    private GatherablePrioritizer _prioritizer = null!;
    private FertileAshOutput _output = null!;
    private Workplace _workplace = null!;
    private NothingToDoInRangeStatus? _noWork;
    private BlockObject _block = null!;
    private readonly AshGatheringPolicy _policy = new();
    private readonly List<Yielder> _plants = new();

    public TimberbornFertileAshFieldWorkplaceBehavior(TimberbornFireRuntime runtime) => _runtime = runtime;
    public void Awake()
    {
        _prioritizer = GetComponent<GatherablePrioritizer>();
        _output = GetComponent<FertileAshOutput>();
        _workplace = GetComponent<Workplace>();
        _noWork = GetComponent<NothingToDoInRangeStatus>();
        _block = GetComponent<BlockObject>();
    }

    public void Update()
    {
        if (!_output.Allowed.Any) return;
        WorkplaceJobOrder.PlaceAsh(_workplace, this, AshHarvestGoods.Order(_prioritizer));

        // A full ash bin yields to the plant search, which may raise its
        // own warning even when ash is in range. Keep plant jobs available.
        if (_output.Inventory is { Enabled: true, IsFull: true }) _noWork?.DeactivateStatus();
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        if (!_runtime.IsWildfireEnabled() || !_output.Allowed.Any) return Decision.ReleaseNow();
        var inventory = _output.Inventory;
        bool enabled = _workplace.Enabled;
        if (!enabled || !inventory.Enabled)
        {
            ReportWait(enabled ? "inventory_disabled" : "workplace_disabled");
            return Decision.ReleaseNow();
        }

        var priority = AshHarvestGoods.Order(_prioritizer);
        var grade = priority.AshGrade();
        bool automatic = grade == WildfireAshQuality.None;
        if (automatic && !_runtime.HasAshDeposits) return Decision.ReleaseNow();
        var candidates = new AshCandidates(grade,
            _output.Allowed.Fertile && inventory.HasUnreservedCapacity(AshHarvestGoods.Unit(WildfireAshQuality.Fertile)),
            _output.Allowed.Tainted && inventory.HasUnreservedCapacity(AshHarvestGoods.Unit(WildfireAshQuality.Tainted)));
        if (!candidates.Any)
        {
            ReportWait("no_ash_capacity");
            return Decision.ReleaseNow();
        }

        long revision = _runtime.FireObservationRevision;
        // Yielding to an empty plant search would start an idle walk and
        // flash the no-work warning between two viable ash trips.
        switch (_policy.NextTurn(priority, revision))
        {
            case AshTurn.Skip:
            case AshTurn.CheckPlantsFirst when HasPlantTargets():
                return Decision.ReleaseNow();
        }

        if (GathererFootprint.Center(_block) is not { } center)
        {
            ReportWait("no_occupied_blocks");
            return Decision.ReleaseNow();
        }
        var executor = agent.GetComponent<AshHarvestExecutor>();
        bool atFlag = ReferenceEquals(agent.GetComponent<Enterer>().CurrentBuilding, GetComponent<Enterable>());
        executor.FailedRoutes.SearchFrom(center, grade, atFlag);
        var tiles = GetComponent<BuildingTerrainRange>().GetRange();
        if (!_runtime.TryFindAshHarvestTarget(center, tiles, candidates, executor.FailedRoutes, out var target))
        {
            if (automatic)
            {
                _policy.NoTarget(revision);
                return Decision.ReleaseNow();
            }
            ReportWait(grade == WildfireAshQuality.Fertile ? "no_clean_ash_target" : "no_contaminated_ash_target");
            return Decision.ReleaseNow();
        }

        var launch = executor.Launch(_workplace, inventory, target);
        if (launch != AshLaunch.Started)
        {
            bool retry = executor.FailedRoutes.TryAlternative(target.CellIndex, revision);
            ReportRefusal(launch);
            return retry ? Decision.ReleaseNextTick() : Decision.ReleaseNow();
        }

        // A reserved, reachable ash job supersedes the last failed plant search.
        _noWork?.DeactivateStatus();
        _policy.Started(priority);
        return agent.GetComponent<AshHarvestBehavior>().Own(executor);
    }

    internal bool HasPlantTargets()
    {
        // The range includes dead bushes. Timberborn's plant search reports
        // no work if all it finds is dead growth without a remaining yield.
        GetComponent<InRangeYielders>().GetYielders(_plants);
        bool found = _plants.Exists(static plant => plant.IsYielding ||
            plant.GetComponent<LivingNaturalResource>() is not { IsDead: true });
        _plants.Clear();
        return found;
    }

    partial void ReportWait(string reason);
    partial void ReportRefusal(AshLaunch refusal);
}
