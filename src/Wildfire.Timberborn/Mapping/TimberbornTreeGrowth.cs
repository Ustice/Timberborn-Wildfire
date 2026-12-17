using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

// Only after the guarded field matched the prior projection and WithUpdates
// proved unchanged placement and generation. No cell outside this footprint
// can have changed. Null asks the caller to use full reconciliation.
internal static class TimberbornTreeGrowth
{
    internal static FireSimMaterialHandoffBatch? Plan(TimberbornNativeMaterialRegistry prior,
        TimberbornNativeMaterialRegistry next, MaterialLayoutUpdates updates, TimberbornOwnedRestoreObservation current,
        FireSimSnapshot field, IFireSimMaterialHandoffSimulator simulator)
    {
        if (updates.RefreshBaseline || updates.MaterialChanges.Count != 1 ||
            !ReferenceEquals(prior.Baseline, next.Baseline) ||
            !ReferenceEquals(prior.CaptureBindings(), next.CaptureBindings())) return null;
        var tree = updates.MaterialChanges[0];
        if (tree.Shape != TimberbornInitialBodyShape.Tree || tree.IsHarvestedTree ||
            !current.CanActivate(tree)) return null;

        bool retained = false;
        var additions = new List<FireSimMaterialHandoffRequest>();
        foreach (var slot in tree.Footprint)
        {
            int cell = slot.CellIndex;
            prior.DesiredCells.TryGetValue(cell, out var before);
            if (!next.DesiredCells.TryGetValue(cell, out var after))
            {
                if (before is not null) return null;
                continue;
            }
            if (after.Contributors.Count != 1 || after.Owner is not { } owner ||
                owner.EntityId != tree.EntityId || !next.IsSlotBound(owner.TargetId, owner.SlotId)) return null;
            if (before is not null)
            {
                if (before.Contributors.Count != 1 || before.Owner != owner ||
                    field.TargetIds[cell] != owner.TargetId || field.SlotIds[cell] != owner.SlotId) return null;
                retained = true;
                continue;
            }
            if (field.TargetIds[cell] != 0 || field.SlotIds[cell] != 0 ||
                simulator.IsSlotKnown(new(owner.TargetId, owner.SlotId))) return null;
            additions.Add(next.CreateFirstActivationRequest(cell, default, simulator));
        }
        return retained && additions.Count > 0
            ? new(checked(field.MaterialAuthority.LastAttemptToken + 1), additions)
            : null;
    }
}
