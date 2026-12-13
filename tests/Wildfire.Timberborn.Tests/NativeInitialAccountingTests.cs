using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Consequences;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeInitialAccountingTests
{
    [Theory]
    [InlineData("DistrictCenter.Folktails")]
    [InlineData("DistrictCenter.IronTeeth")]
    public void SettlementIdentitySeedsTheFirstFieldRegardlessOfCaptureOrder(string district)
    {
        var first = Building("10000000-0000-0000-0000-000000000001", district);
        var second = Building("10000000-0000-0000-0000-000000000002", district);
        var other = Building("00000000-0000-0000-0000-000000000001", "Path.Folktails");
        uint seed = Seed(first);
        Assert.NotEqual(0u, seed);
        Assert.Equal(seed, Seed(other, second, first));
        Assert.Equal(seed, Seed(first, second, other));
        Assert.NotEqual(seed, Seed(second, other));
        Assert.NotEqual(seed, Seed(other));
        Assert.NotEqual(0u, Seed());
    }

    private static TimberbornInitialMaterialBody Building(string id, string spec) =>
        new(Guid.Parse(id), spec, TimberbornInitialBodyShape.Structure, [new(new(0, 0, 0), 0)], [], [], []);

    private static uint Seed(params TimberbornInitialMaterialBody[] bodies)
    {
        var grid = new FireGrid(1, 1, 1);
        var capture = new TimberbornInitialWorldCapture(grid, bodies, [], [], new(grid, [], [], []));
        return TimberbornNativeInitialAccounting.ComposeNew(capture, FireSimParameters.Default).Seed;
    }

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
