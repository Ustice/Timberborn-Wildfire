using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class RecoveredStockCompilationTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly FireGrid Grid = new(1, 1, 1);

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(200)]
    public void StockQuantityDoesNotCreateStructuralCapacityOrDuplicateMaterial(int quantity)
    {
        var body = Body(quantity: quantity);
        var compiled = Compile(body);
        var state = Assert.Single(compiled.CreateDamage(Grid).States).Value;
        Assert.Equal(TimberbornBurnDamageTargetKind.Storage, state.TargetKind);
        Assert.Equal(0, state.DamageCapacity);
        Assert.Equal(0, state.FuelValue);
        Assert.Equal(NativeBurnTargetFamily.RecoveredStock, body.Family);
        Assert.Equal(2, Assert.Single(compiled.Projections).Parts.Count);
        Assert.Equal(TimberbornResourceFuelCatalog.Default.Lookup("Log").FuelValue,
            Assert.Single(compiled.Projections[0].Parts, part => part.IsStorage).InitialFuel);
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("yield")]
    [InlineData("cost")]
    [InlineData("role")]
    [InlineData("unknown-good")]
    public void RecoveredStockCannotHideAnUnsupportedBodyOrInventory(string mutation) =>
        Assert.Throws<NotSupportedException>(() => Compile(Body(mutation)));

    private static TimberbornInitialMaterialBody Body(string? mutation = null, int quantity = 3) => new(Id,
        mutation == "profile" ? "Pine" : "RecoveredGoodStack", TimberbornInitialBodyShape.RecoveredGoodStack,
        [new(new(0, 0, 0), 0)], mutation == "yield" ? [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", 2, "Log", 2, false, true)] : [],
        [new(new(mutation == "role" ? TimberbornNativeInventoryRole.GoodStack : TimberbornNativeInventoryRole.RecoveredGoodStack, "GoodStack"),
            true, [new(mutation == "unknown-good" ? "MysteryGood" : "Log", quantity)])], mutation == "cost" ? [new("Log", 3)] : null);

    private static TimberbornCompiledInitialBodies Compile(TimberbornInitialMaterialBody body) => TimberbornInitialBodyCompiler.Compile(
        new(Grid, [body], [], [], new(Grid, [], [], [])), [TimberbornNativeInitialAccounting.Select(body)]);
}
