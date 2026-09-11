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
        TimberbornInitialBodyShape.Tree => NativeBurnTargetFamily.Tree,
        TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation => NativeBurnTargetFamily.Crop,
        _ when IsPassiveShape(shape) => NativeBurnTargetFamily.Passive,
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    internal static void RequireInert(TimberbornInitialMaterialBody body)
    {
        if (!IsPassiveShape(body.Shape) || body.ConstructionResources is not null || body.BodyProfile.FuelValue != 0 || body.BodyProfile.Flammability != 0 ||
            body.BodyProfile.DamageCapacity != 0)
            throw new NotSupportedException("Passive native occupancy cannot contain a burnable body definition.");
        RequireInertContents(body);
    }

    internal static void RequireInertContents(TimberbornInitialMaterialBody body)
    {
        foreach (var yield in body.Yields) RequireInertGood(yield.DeclaredGoodId);
        foreach (var good in body.Inventories.SelectMany(inventory => inventory.Stock)) RequireInertGood(good.ResourceId);
    }

    private static void RequireInertGood(string good)
    {
        TimberbornMaterialProjectionCompiler.RequireGood(good);
        var profile = TimberbornResourceFuelCatalog.Default.Lookup(good);
        if (profile.FuelValue != 0 || profile.Flammability != 0 || profile.Explosive || profile.Contaminated)
            throw new NotSupportedException("Passive native occupancy has material requiring a concrete consequence route.");
    }
}
