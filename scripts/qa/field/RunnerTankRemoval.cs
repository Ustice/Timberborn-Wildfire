#if RUNNER_DRILL
using Timberborn.BlockSystem;
using Timberborn.DeconstructionSystem;
using Timberborn.EntitySystem;
using Timberborn.RecoveredGoodSystem;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
using UnityEngine;

namespace Wildfire.Research;

// Only the disposable, single-flag drill may remove this specific building.
// Let the game handle deconstruction, inventory cleanup and recovered goods.
internal sealed class RunnerTankRemoval(EntityRegistry registry,EntityService service)
{
    private Guid tankId;
    private string previous;

    internal void Remove(Inventory source)
    {
        var block=source.GetComponent<BlockObject>();
        var entity=source.GetComponent<EntityComponent>();
        if (!block.Positioned || block.IsPreview || block.Coordinates!=new Vector3Int(25,18,4) ||
            source.GetComponent<TemplateSpec>().TemplateName!="MediumTank.Folktails" ||
            !source.GetEnabledComponent<Deconstructible>() || tankId!=Guid.Empty)
            throw new InvalidDataException("Unexpected demolition target");
        RecordPiles(240);
        tankId=entity.EntityId;
        int stock=source.AmountInStock("Water");
        service.Delete(block);
        if (!entity.Deleted || registry.Entities.Any(e=>e.EntityId==tankId))
            throw new InvalidDataException("Tank still registered after deletion");
        Debug.Log($"REMOVAL deleted 240 water={stock}");
    }

    internal void Observe(int step)
    {
        if (step>320 && step%40!=0) return;
        RecordPiles(step);
    }

    private void RecordPiles(int step)
    {
        var piles=new List<string>();
        foreach (var entity in registry.Entities)
        {
            if (tankId!=Guid.Empty && entity.EntityId==tankId)
                throw new InvalidDataException("Deleted tank reappeared");
            if (!entity.TryGetComponent(out RecoveredGoodStack stack) || !stack.Enabled) continue;
            var block=entity.GetComponent<BlockObject>();
            foreach (var good in stack.Inventory.Stock)
                if (good.Amount>0) piles.Add($"{good.GoodId}={good.Amount}@{block.Coordinates}");
        }
        piles.Sort(StringComparer.Ordinal);
        string contents=piles.Count==0 ? "empty" : string.Join(" ",piles);
        if (contents==previous) return;
        previous=contents;
        Debug.Log($"REMOVAL stacks {step} {contents}");
    }
}
#endif
