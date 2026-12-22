using Timberborn.BehaviorSystem;
using Timberborn.Planting;
using Timberborn.WorkSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>Owns the delivery. Only a trip to an empty plot can continue into native planting.</summary>
public sealed class FertilizerBehavior : Behavior, IJobBehavior
{
    private Vector3Int? _seedbed;
    internal void PlantNext(Vector3Int ground) => _seedbed = ground;

    public override Decision Decide(BehaviorAgent agent)
    {
        if (_seedbed is not { } ground) return Decision.ReleaseNow();
        _seedbed = null;
        var planter = agent.GetComponent<Planter>();
        var behavior = agent.GetComponent<PlantBehavior>();
        planter.Reserve(ground);
        var decision = behavior.StartPlanting(agent);
        return decision.ShouldReleaseNow ? decision : Decision.TransferNow(behavior, in decision);
    }

    internal Decision Own(FertilizerExecutor executor)
    {
        _seedbed = null;
        var decision = executor.Planting ? Decision.ReturnWhenFinished(executor) : Decision.ReleaseWhenFinished(executor);
        return Decision.TransferNow(this, in decision);
    }
}
