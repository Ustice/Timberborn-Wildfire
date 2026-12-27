using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>One-time body capacity policy for a new owned world, never a restore or stock refresh policy.</summary>
internal static class TimberbornNativeInitialAccounting
{
    internal static TimberbornInitialOwnedPlan ComposeNew(TimberbornInitialWorldCapture capture,
        FireSimParameters parameters)
    {
        // Capture orders bodies by native ID. Prefer a settlement identity over shared map vegetation.
        // Reopening the same pre-mod save repeats the seed. After adoption only the snapshot owns it.
        var district = capture.Bodies.FirstOrDefault(body => body.SpecId.StartsWith("DistrictCenter.", StringComparison.Ordinal));
        Guid identity = district?.EntityId ?? capture.Bodies.FirstOrDefault()?.EntityId ?? Guid.NewGuid();
        uint seed = 2166136261u;
        foreach (byte value in identity.ToByteArray())
            seed = unchecked((seed ^ value) * 16777619u);
        return Compose(capture, parameters, seed == 0 ? 1u : seed);
    }

    internal static TimberbornInitialOwnedPlan Compose(TimberbornInitialWorldCapture capture,
        FireSimParameters parameters, uint seed) => new(capture.Bodies.Select(Select), parameters, seed);

    internal static TimberbornInitialBodySelection Select(TimberbornInitialMaterialBody body)
    {
        bool passive = body.Family is NativeBurnTargetFamily.Passive or NativeBurnTargetFamily.RecoveredStock;
        bool catalog = !passive && !body.IsHarvestedTree &&
            (body.PhysicalBodyKind is TimberbornBurnDamageTargetKind.Structure or TimberbornBurnDamageTargetKind.Brush || !body.BodyProfile.Known);
        var primary = catalog || passive || body.IsHarvestedTree ? null : PrimaryYield(body);
        return new(body.EntityId, catalog ? TimberbornInitialAccountingBasis.CatalogBodyProfile : TimberbornInitialAccountingBasis.NativeResourceAmounts,
            body.Yields.Select(yield => new TimberbornInitialYieldSelection(yield.ComponentName, yield.Role,
                ReferenceEquals(yield, primary) ? TimberbornInitialYieldUse.Declared : TimberbornInitialYieldUse.Excluded)),
            body.Inventories.Select(inventory => new TimberbornInitialInventorySelection(inventory.Declaration,
                TimberbornInitialInventoryUse.Excluded)));
    }

    private static TimberbornNamedYieldMaterial PrimaryYield(TimberbornInitialMaterialBody body)
    {
        // Capacity describes the body once. Seasonal fruit/resin and stored harvest are not more wood.
        // A declared native yield is an explicit capacity choice, not a replacement for actual stock.
        var cuttable = body.Yields.Where(yield => yield.Role == TimberbornCapturedYieldRole.Cuttable).ToArray();
        var candidates = body.Shape == TimberbornInitialBodyShape.Tree || cuttable.Length != 0 ? cuttable :
            body.Yields.Where(yield => yield.Role == TimberbornCapturedYieldRole.Gatherable).ToArray();
        if (candidates.Length != 1 || candidates[0].DeclaredAmount <= 0)
            throw new NotSupportedException($"Native body {body.SpecId} requires one positive primary yield for initial capacity.");
        return candidates[0];
    }
}
