using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>Ground stock is a separate material generation; native tree footprint bindings never imply activated fuel.</summary>
internal static class TimberbornHarvestedTreeMaterial
{
    internal static TimberbornMaterialProjection Compile(TimberbornInitialMaterialBody body)
    {
        var ground = body.Footprint.Where(slot => slot.LocalCoordinates.Z == 0).ToArray();
        if (body.Shape != TimberbornInitialBodyShape.Tree || ground.Length != 1 || body.Inventories.Count != 1 ||
            body.Inventories[0].Declaration.Role != TimberbornNativeInventoryRole.GoodStack)
            throw new NotSupportedException("Harvested tree stock requires one native ground cell and its exact ground inventory.");
        // A single captured inventory already has unique, ordered goods.
        var parts = body.Inventories[0].Stock.Select(static good =>
        {
            TimberbornMaterialProjectionCompiler.RequireGood(good.ResourceId);
            return TimberbornMaterialPart.StoredGood(good.ResourceId);
        });
        return new(body.EntityId, ground, parts, TimberbornOwnedRemnantValidation.HarvestedStockGeneration);
    }

    // The caller has matched the previous projection to the guarded field.
    // A final pickup can only remove a single, unshared ground-stock slot.
    // Any movement, reveal or new activation needs the general planner.
    internal static FireSimMaterialHandoffBatch? PlanPickup(TimberbornNativeMaterialRegistry prior,
        TimberbornNativeMaterialRegistry next, FireSimSnapshot field, IReadOnlyCollection<Guid> detached)
    {
        if (next.DesiredCells.Count + 1 != prior.DesiredCells.Count ||
            !ReferenceEquals(prior.CaptureBindings(), next.CaptureBindings()) ||
            next.ChangedFootprintsFrom(prior) is not { Count: > 0 } cells) return null;

        FireSimMaterialHandoffRequest? pickup = null;
        foreach (int cell in cells)
        {
            if (!prior.DesiredCells.TryGetValue(cell, out var before) || before.Contributors.Count != 1 ||
                before.Owner is not { } owner || !prior.IsBound(owner) || !owner.MatchesSlot(field, cell)) return null;
            if (next.DesiredCells.TryGetValue(cell, out var after))
            {
                if (after.Owner != owner || after.Contributors.Count != 1) return null;
                continue;
            }
            if (pickup is not null || !detached.Contains(owner.EntityId) ||
                prior.GetMaterialGeneration(owner.TargetId, owner.SlotId) != TimberbornOwnedRemnantValidation.HarvestedStockGeneration)
                return null;
            pickup = next.CreateBaselineRequest(cell, new(owner.TargetId, owner.SlotId));
        }
        if (pickup is null) return null;
        TimberbornDesiredMaterialReconciliation.ValidateKnownSlots(field, next);
        return new(checked(field.MaterialAuthority.LastAttemptToken + 1), new[] { pickup });
    }

    internal static void BindInitialFootprints(TimberbornNativeMaterialRegistry registry, IReadOnlyList<TimberbornInitialMaterialBody> bodies)
    {
        var initial = bodies.Where(body => body.IsHarvestedTree && !registry.HasEntityBinding(body.EntityId))
            .Select(body => new TimberbornMaterialProjection(body.EntityId, body.Footprint, new[] { TimberbornMaterialPart.Tree(body.SpecId) })).ToArray();
        if (initial.Length != 0) registry.Reconcile(initial, Array.Empty<Guid>());
        // Caller immediately replaces these definitions with the current ground-stock projections
        // before creating or handing off any GPU material. Upper tree slots have never been active.
    }
}
