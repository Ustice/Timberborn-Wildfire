using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.Gathering;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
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
    private BlockObject _block = null!;
    private string? _lastWait;
    public TimberbornFertileAshFieldWorkplaceBehavior(TimberbornFireRuntime runtime) => _runtime = runtime;
    public void Awake()
    {
        _prioritizer = GetComponent<GatherablePrioritizer>();
        _inventory = GetComponent<FertileAshOutput>().Inventory;
        _workplace = GetComponent<Workplace>();
        _block = GetComponent<BlockObject>();
    }
    public void Update() => TimberbornWorkplaceBehaviors.PrioritizeRoutine(_workplace, this);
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
        var quality = AshHarvestGoods.Priority(_prioritizer.PrioritizedGatherable?.GetSpec<TemplateSpec>().TemplateName);
        if (quality == WildfireAshQuality.None || !_runtime.IsWildfireEnabled()) return Decision.ReleaseNow();
        if (!_workplace.Enabled) return YieldToGathering("workplace_disabled");
        if (!_inventory.Enabled) return YieldToGathering("inventory_disabled");
        if (!_inventory.HasUnreservedCapacity(AshHarvestGoods.Unit(quality))) return YieldToGathering("no_ash_capacity");
        if (Center(_block) is not { } center) return YieldToGathering("no_occupied_blocks");
        var executor = agent.GetComponent<AshHarvestExecutor>();
        if (!_runtime.TryFindAshHarvestTarget(center, quality, executor.FailedRoutes, out var target))
            return YieldToGathering(quality == WildfireAshQuality.Fertile ? "no_clean_ash_target" : "no_contaminated_ash_target");
        if (executor.TryLaunch(_workplace, _inventory, target))
            return agent.GetComponent<AshHarvestBehavior>().Own(executor);

        // Give this worker a chance to try the next site after rejecting a
        // path. Once no sites remain, let native gathering look for food.
        if (executor.FailedRoutes?.Deferred(target.CellIndex, _runtime.FireObservationRevision) == true)
        {
            ReportWait(executor.AdmissionStatus);
            return Decision.ReleaseNextTick();
        }
        return YieldToGathering(executor.AdmissionStatus);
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
