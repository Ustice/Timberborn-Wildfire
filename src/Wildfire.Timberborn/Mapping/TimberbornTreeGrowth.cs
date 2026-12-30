using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

// Only after the guarded field matched the prior projection and WithUpdates
// proved unchanged placement and generation. No cell outside these footprints
// can have changed. Null asks the caller to use full reconciliation.
internal static class TimberbornTreeGrowth
{
    internal static FireSimMaterialHandoffBatch? Plan(TimberbornNativeMaterialRegistry prior,
        TimberbornNativeMaterialRegistry next, MaterialLayoutUpdates updates, TimberbornOwnedRestoreObservation current,
        FireSimSnapshot field, IFireSimMaterialHandoffSimulator simulator)
    {
        if (updates.RefreshBaseline || updates.Plants == 0 || updates.Piles != 0 ||
            !ReferenceEquals(prior.Baseline, next.Baseline) ||
            !ReferenceEquals(prior.CaptureBindings(), next.CaptureBindings())) return null;

        // A restock can coincide with growth. Every building must keep its
        // owner and every tree must add at least one never-used layer.
        var additions = new List<FireSimMaterialHandoffRequest>();
        foreach (var body in updates.MaterialChanges)
        {
            if (body.Shape == TimberbornInitialBodyShape.Tree)
            {
                if (body.IsHarvestedTree || !current.CanActivate(body) || !AddLayers(body)) return null;
            }
            else if (!MaterialLayoutUpdates.KeepsBuildingOwner(body, prior, next, field)) return null;
        }
        return new(checked(field.MaterialAuthority.LastAttemptToken + 1), additions);

        bool AddLayers(TimberbornInitialMaterialBody tree)
        {
            int start = additions.Count;
            bool retained = false;
            foreach (var slot in tree.Footprint)
            {
                int cell = slot.CellIndex;
                prior.DesiredCells.TryGetValue(cell, out var before);
                if (!next.DesiredCells.TryGetValue(cell, out var after))
                {
                    if (before is not null) return false;
                    continue;
                }
                if (after.Contributors.Count != 1 || after.Owner is not { } owner ||
                    owner.EntityId != tree.EntityId || !next.IsSlotBound(owner.TargetId, owner.SlotId)) return false;
                if (before is not null)
                {
                    if (before.Contributors.Count != 1 || before.Owner != owner ||
                        !owner.MatchesSlot(field, cell)) return false;
                    retained = true;
                    continue;
                }
                if (field.TargetIds[cell] != 0 || field.SlotIds[cell] != 0 ||
                    simulator.IsSlotKnown(new(owner.TargetId, owner.SlotId))) return false;
                additions.Add(next.CreateFirstActivationRequest(cell, default, simulator));
            }
            return retained && additions.Count > start;
        }
    }
}
