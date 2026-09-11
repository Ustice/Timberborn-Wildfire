using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Consequences;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeInitialAccountingTests
{
    [Fact]
    public void TreeCapacityUsesDeclaredWoodOnceAndExcludesSeasonalYield()
    {
        var body = Body("Pine", TimberbornInitialBodyShape.Tree,
            [Yield("Cuttable", TimberbornCapturedYieldRole.Cuttable, "Log", 0, 2),
             Yield("Gatherable", TimberbornCapturedYieldRole.Gatherable, "PineResin", 1, 2)]);
        var choice = TimberbornNativeInitialAccounting.Select(body);
        Assert.Equal(TimberbornInitialAccountingBasis.NativeResourceAmounts, choice.Accounting);
        Assert.Equal(TimberbornInitialYieldUse.Declared, choice.Yields.Single(yield => yield.ComponentName == "Cuttable").Use);
        Assert.Equal(TimberbornInitialYieldUse.Excluded, choice.Yields.Single(yield => yield.ComponentName == "Gatherable").Use);
        Assert.Equal(0, body.Yields.Single(yield => yield.ComponentName == "Cuttable").ActualAmount);
    }

    [Theory]
    [InlineData("Canola", TimberbornInitialBodyShape.Crop, TimberbornCapturedYieldRole.Cuttable)]
    [InlineData("BlueberryBush", TimberbornInitialBodyShape.Vegetation, TimberbornCapturedYieldRole.Gatherable)]
    public void NaturalPrimaryRoleIsExplicit(string spec, TimberbornInitialBodyShape shape, TimberbornCapturedYieldRole role)
    {
        var choice = TimberbornNativeInitialAccounting.Select(Body(spec, shape, [Yield("Primary", role, "Berries", 0, 3)]));
        Assert.Equal(TimberbornInitialYieldUse.Declared, Assert.Single(choice.Yields).Use);
    }

    [Fact]
    public void AmbiguousOrAbsentNaturalYieldRejects()
    {
        Assert.Throws<NotSupportedException>(() => TimberbornNativeInitialAccounting.Select(Body("Pine", TimberbornInitialBodyShape.Tree, [])));
        Assert.Throws<NotSupportedException>(() => TimberbornNativeInitialAccounting.Select(Body("Pine", TimberbornInitialBodyShape.Tree,
            [Yield("A", TimberbornCapturedYieldRole.Cuttable, "Log", 1, 2), Yield("B", TimberbornCapturedYieldRole.Cuttable, "Log", 1, 2)])));
    }

    [Theory]
    [InlineData("DistrictCenter.IronTeeth", TimberbornInitialBodyShape.Structure, TimberbornInitialAccountingBasis.CatalogBodyProfile)]
    [InlineData("Succulent", TimberbornInitialBodyShape.Tree, TimberbornInitialAccountingBasis.CatalogBodyProfile)]
    [InlineData("UnknownFixture", TimberbornInitialBodyShape.Unknown, TimberbornInitialAccountingBasis.NativeResourceAmounts)]
    internal void InertCapacityNeverCountsResourceRoles(string spec, TimberbornInitialBodyShape shape, TimberbornInitialAccountingBasis basis)
    {
        var choice = TimberbornNativeInitialAccounting.Select(Body(spec, shape, [Yield("Water", TimberbornCapturedYieldRole.Cuttable, "Water", 2, 2)]));
        Assert.Equal(basis, choice.Accounting);
        Assert.All(choice.Yields, yield => Assert.Equal(TimberbornInitialYieldUse.Excluded, yield.Use));
    }

    private static TimberbornInitialMaterialBody Body(string spec, TimberbornInitialBodyShape shape, TimberbornNamedYieldMaterial[] yields) =>
        new(Guid.NewGuid(), spec, shape, [new(new(0, 0, 0), 0)], yields, [],
            shape == TimberbornInitialBodyShape.Structure ? [new("Log", 20)] : null);
    private static TimberbornNamedYieldMaterial Yield(string name, TimberbornCapturedYieldRole role, string good, int actual, int declared) =>
        new(role, name, good, actual, good, declared, false, true);
}
