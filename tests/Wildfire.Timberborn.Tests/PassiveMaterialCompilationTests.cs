using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class PassiveMaterialCompilationTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly FireGrid Grid = new(1, 1, 1);

    [Theory]
    [InlineData(TimberbornInitialBodyShape.Infrastructure, "Path")]
    [InlineData(TimberbornInitialBodyShape.Unknown, "MediumRelic")]
    [InlineData(TimberbornInitialBodyShape.GoodStack, "GoodStack.ScrapMetal")]
    public void PassiveOccupancyKeepsItsIdentityAndZeroAccounting(TimberbornInitialBodyShape shape, string spec)
    {
        var body = Body(shape, spec);
        var result = Compile(body, Choice(body));
        var state = Assert.Single(result.CreateDamage(Grid).States).Value;
        Assert.Equal(NativeBurnTargetFamily.Passive, body.Family);
        Assert.Equal("passive:entity:" + Id.ToString("D"), state.TargetKey.StableId);
        Assert.Equal(0, state.DamageCapacity);
        Assert.Equal(0, state.FuelValue);
        Assert.Equal(TimberbornBurnMaterialKind.NonBurnable, state.MaterialKind);
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile(result.Projections, []);
        var material = registry.ResolveCell(0);
        Assert.Equal(Id, material.Owner!.Value.EntityId);
        Assert.Equal(PackedCell.Pack(0, 0, 0, 0, 1, 0), material.PackedDefinition);
    }

    [Theory]
    [InlineData("Log")]
    [InlineData("Explosives")]
    [InlineData("Badwater")]
    [InlineData("MysteryGood")]
    public void UnimplementedBurnableOrHazardousStockCannotHideBehindPassiveOccupancy(string good)
    {
        var body = Body(TimberbornInitialBodyShape.GoodStack, "LooseStack",
            [new(new(TimberbornNativeInventoryRole.GoodStack, "GoodStack"), true, [new(good, 2)])]);
        Assert.Throws<NotSupportedException>(() => Compile(body, Choice(body)));
    }

    [Fact]
    public void KnownBurnableBodyCannotMasqueradeAsPassive()
    {
        var body = Body(TimberbornInitialBodyShape.Unknown, "Pine");
        Assert.Throws<NotSupportedException>(() => Compile(body, Choice(body)));
    }

    [Fact]
    public void InertStockMustBeExplicitlyExcludedFromBodyAccounting()
    {
        var body = Body(TimberbornInitialBodyShape.GoodStack, "LooseScrap",
            [new(new(TimberbornNativeInventoryRole.GoodStack, "GoodStack"), false, [new("ScrapMetal", 200)])]);
        var result = Compile(body, Choice(body));
        Assert.Equal(0, Assert.Single(result.CreateDamage(Grid).States).Value.DamageCapacity);
        var invalid = new TimberbornInitialBodySelection(Id, TimberbornInitialAccountingBasis.NativeResourceAmounts, [],
            body.Inventories.Select(inventory => new TimberbornInitialInventorySelection(inventory.Declaration, TimberbornInitialInventoryUse.PhysicalStock)));
        Assert.Throws<NotSupportedException>(() => Compile(body, invalid));
        Assert.Equal(200, body.Inventories[0].Stock[0].Amount);
    }

    private static TimberbornInitialMaterialBody Body(TimberbornInitialBodyShape shape, string spec,
        TimberbornInventoryMaterial[]? inventories = null) => new(Id, spec, shape, [new(new(0, 0, 0), 0)], [], inventories ?? [], null);
    private static TimberbornInitialBodySelection Choice(TimberbornInitialMaterialBody body) => new(Id,
        TimberbornInitialAccountingBasis.NativeResourceAmounts, [], body.Inventories.Select(inventory =>
            new TimberbornInitialInventorySelection(inventory.Declaration, TimberbornInitialInventoryUse.Excluded)));
    private static TimberbornCompiledInitialBodies Compile(TimberbornInitialMaterialBody body, TimberbornInitialBodySelection choice) =>
        TimberbornInitialBodyCompiler.Compile(new(Grid, [body], [], [], new(Grid, [], [], [])), [choice]);
}
