using Timberborn.BuildingsNavigation;
using Timberborn.Yielding;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.Gathering;
using Timberborn.InventorySystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.WorkSystem;
using Timberborn.EntitySystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

public sealed class TimberbornFertileAshFieldWorkplaceBehavior : WorkplaceBehavior, IAwakableComponent, IUpdatableComponent
{
    private readonly TimberbornFireRuntime _runtime;
    private GatherablePrioritizer _prioritizer = null!;
    private Inventory _inventory = null!;
    private Workplace _workplace = null!;
    private NothingToDoInRangeStatus? _noWork;
    private BlockObject _block = null!;
    private readonly AshGatheringPolicy _policy = new();
    private readonly List<Yielder> _plants = new();
    private string? _lastWait;
    public TimberbornFertileAshFieldWorkplaceBehavior(TimberbornFireRuntime runtime) => _runtime = runtime;
    public void Awake()
    {
        _prioritizer = GetComponent<GatherablePrioritizer>();
        _inventory = GetComponent<FertileAshOutput>().Inventory;
        _workplace = GetComponent<Workplace>();
        _noWork = GetComponent<NothingToDoInRangeStatus>();
        _block = GetComponent<BlockObject>();
    }

    // With a berry or other native priority let Timberborn offer its jobs
    // first. It releases immediately if no native gathering is possible.
    public void Update()
    {
        var position = AshHarvestGoods.Order(_prioritizer) == GatheringPriority.PlantsFirst
            ? RoutinePosition.BeforeIdle : RoutinePosition.First;
        TimberbornWorkplaceBehaviors.PlaceRoutine(_workplace, this, position);
        // A full ash bin yields to the plant search, which may raise its
        // own warning even when ash is in range. Keep plant jobs available.
        if (_inventory is { Enabled: true, IsFull: true }) _noWork?.DeactivateStatus();
    }

    internal static Vector3Int? Center(BlockObject block)
    {
        if (!block || !block.Positioned) return null;
        var occupied = block.PositionedBlocks?.GetOccupiedCoordinates().ToArray();
        if (occupied is null || occupied.Length == 0) return null;
        if (occupied.Length == 1) return occupied[0];
        return occupied.OrderBy(p => p.x).ThenBy(p => p.y).ThenBy(p => p.z).ElementAt(occupied.Length / 2);
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        if (!_runtime.IsWildfireEnabled()) return Decision.ReleaseNow();
        if (!_workplace.Enabled) return YieldToGathering("workplace_disabled");
        if (!_inventory.Enabled) return YieldToGathering("inventory_disabled");
        var priority = AshHarvestGoods.Order(_prioritizer);
        var grade = priority.AshGrade();
        bool automatic = grade == WildfireAshQuality.None;
        if (automatic && !_runtime.HasAshDeposits) return Decision.ReleaseNow();
        var candidates = new AshCandidates(grade,
            _inventory.HasUnreservedCapacity(AshHarvestGoods.Unit(WildfireAshQuality.Fertile)),
            _inventory.HasUnreservedCapacity(AshHarvestGoods.Unit(WildfireAshQuality.Tainted)));
        if (!candidates.Any) return YieldToGathering("no_ash_capacity");
        long revision = _runtime.FireObservationRevision;
        // Yielding to an empty plant search would start an idle walk and
        // flash the no-work warning between two viable ash trips.
        switch (_policy.NextTurn(priority, revision))
        {
            case AshTurn.Skip:
            case AshTurn.CheckPlantsFirst when HasPlantTargets():
                return Decision.ReleaseNow();
        }

        if (Center(_block) is not { } center) return YieldToGathering("no_occupied_blocks");
        var executor = agent.GetComponent<AshHarvestExecutor>();
        var tiles = GetComponent<BuildingTerrainRange>().GetRange();
        if (!_runtime.TryFindAshHarvestTarget(center, tiles, candidates, executor.FailedRoutes, out var target))
        {
            if (automatic)
            {
                _policy.NoTarget(revision);
                return Decision.ReleaseNow();
            }
            return YieldToGathering(grade == WildfireAshQuality.Fertile ? "no_clean_ash_target" : "no_contaminated_ash_target");
        }
        if (executor.TryLaunch(_workplace, _inventory, target))
        {
            // Native gathering only knows about plant searches. A reserved,
            // reachable ash job supersedes its last unsuccessful search.
            _noWork?.DeactivateStatus();
            _policy.Started(priority);
            return agent.GetComponent<AshHarvestBehavior>().Own(executor);
        }

        if (executor.FailedRoutes.TryAlternative(target.CellIndex, revision))
        {
            ReportWait(executor.AdmissionStatus);
            return Decision.ReleaseNextTick();
        }
        return YieldToGathering(executor.AdmissionStatus);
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

    private Decision YieldToGathering(string reason)
    {
        ReportWait(reason);
        return Decision.ReleaseNow();
    }

    [System.Diagnostics.Conditional("WILDFIRE_STEP_MESSAGES")]
    private void ReportWait(string reason)
    {
        if (_lastWait == reason) return;
        _lastWait = reason;
        Debug.Log($"wildfire_ash_harvest_wait workplace={GetComponent<EntityComponent>().EntityId:D} reason={reason}");
    }
}
