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
        var parts = body.Inventories[0].Stock.Select(good => good.ResourceId).Distinct(StringComparer.Ordinal).Select(good =>
        {
            TimberbornMaterialProjectionCompiler.RequireGood(good);
            return TimberbornMaterialPart.StoredGood(good);
        }).ToArray();
        return new(body.EntityId, ground, parts, TimberbornOwnedRemnantValidation.HarvestedStockGeneration);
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
