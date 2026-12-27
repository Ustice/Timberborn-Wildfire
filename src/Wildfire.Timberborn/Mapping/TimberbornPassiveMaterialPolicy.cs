namespace Wildfire.Timberborn.Mapping;

/// <summary>Retain inert native occupancy and identity without claiming an unimplemented effect route.</summary>
internal static class TimberbornPassiveMaterialPolicy
{
    internal static bool IsPassiveShape(TimberbornInitialBodyShape shape) => shape is
        TimberbornInitialBodyShape.Infrastructure or TimberbornInitialBodyShape.GoodStack or TimberbornInitialBodyShape.Unknown;

    internal static NativeBurnTargetFamily Family(TimberbornInitialBodyShape shape) => shape switch
    {
        TimberbornInitialBodyShape.Structure => NativeBurnTargetFamily.Structure,
        TimberbornInitialBodyShape.Stockpile => NativeBurnTargetFamily.Stockpile,
        TimberbornInitialBodyShape.RecoveredGoodStack => NativeBurnTargetFamily.RecoveredStock,
        TimberbornInitialBodyShape.Brush => NativeBurnTargetFamily.Brush,
        TimberbornInitialBodyShape.Tree => NativeBurnTargetFamily.Tree,
        TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation => NativeBurnTargetFamily.Crop,
        _ when IsPassiveShape(shape) => NativeBurnTargetFamily.Passive,
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    private static bool InertBody(TimberbornInitialMaterialBody body) =>
        IsPassiveShape(body.Shape) && body.ConstructionResources is null &&
        body.BodyProfile is { FuelValue: 0, Flammability: 0, DamageCapacity: 0 };

    private static bool InertGood(TimberbornResourceFuelProfile profile) =>
        profile is { Known: true, FuelValue: 0, Flammability: 0, Explosive: false, Contaminated: false };

    // Called after matching identity, footprint, construction and yield count.
    // A ruin occupies the same cells as scrap is removed. Let depletion,
    // role changes and stock remain subject to the full comparison.
    internal static bool SameInertYieldLayout(TimberbornInitialMaterialBody body,
        TimberbornNamedYieldMaterial before, TimberbornNamedYieldMaterial after) =>
        body.Yields.Count == 1 && body.Inventories.Count == 0 && InertBody(body) &&
        before.Role == TimberbornCapturedYieldRole.Unclassified && before.SameDeclaration(after) &&
        before.YieldEnabled && after.YieldEnabled && before.ActualAmount > 0 && after.ActualAmount > 0 &&
        before.GoodProfile.ResourceId == before.DeclaredGoodId && InertGood(before.GoodProfile);

    internal static void RequireInert(TimberbornInitialMaterialBody body)
    {
        if (!InertBody(body))
            throw new NotSupportedException("Passive native occupancy cannot contain a burnable body definition.");
        RequireInertContents(body);
    }

    internal static void RequireInertContents(TimberbornInitialMaterialBody body)
    {
        for (int i = 0; i < body.Yields.Count; i++)
            RequireInertGood(body.Yields[i].DeclaredGoodId);
        for (int i = 0; i < body.Inventories.Count; i++)
        {
            var stock = body.Inventories[i].Stock;
            for (int j = 0; j < stock.Count; j++) RequireInertGood(stock[j].ResourceId);
        }
    }

    private static void RequireInertGood(string good)
    {
        TimberbornMaterialProjectionCompiler.RequireGood(good);
        var profile = TimberbornResourceFuelCatalog.Default.Lookup(good);
        if (!InertGood(profile))
            throw new NotSupportedException("Passive native occupancy has material requiring a concrete consequence route.");
    }
}
