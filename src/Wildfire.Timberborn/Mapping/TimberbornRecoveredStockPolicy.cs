namespace Wildfire.Timberborn.Mapping;

/// <summary>A recovered pile has no structural body budget; its exact physical goods use the owned inventory route.</summary>
internal static class TimberbornRecoveredStockPolicy
{
    internal static void RequireSupported(TimberbornInitialMaterialBody body)
    {
        if (body.Shape != TimberbornInitialBodyShape.RecoveredGoodStack || body.ConstructionResources is not null ||
            body.Yields.Count != 0 || body.BodyProfile.FuelValue != 0 || body.BodyProfile.Flammability != 0 ||
            body.BodyProfile.DamageCapacity != 0)
            throw new NotSupportedException("Recovered stock cannot assert structural or natural body material.");
        TimberbornInventoryDeclarationCapture.RequireMaterialSupport(body.Shape,
            body.Inventories.Select(inventory => inventory.Declaration).ToArray());
        foreach (var good in body.Inventories.Single().Stock)
            TimberbornMaterialProjectionCompiler.RequireGood(good.ResourceId);
    }
}
