using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class UnknownConstructedMaterialTests
{
    private static readonly FireGrid Grid = new(1, 1, 1);

    [Theory]
    [InlineData("Path")]
    [InlineData("DistrictCenter.IronTeeth")]
    [InlineData("GathererFlag.IronTeeth")]
    public void UnknownBodyKeepsPhysicalConstructionAndZeroChosenMaterial(string spec)
    {
        var body = Body(spec, []);
        var compiled = Compile(body);
        var state = Assert.Single(compiled.CreateDamage(Grid).States).Value;
        Assert.Equal(NativeBurnTargetFamily.Structure, body.Family);
        Assert.Equal(TimberbornBurnDamageTargetKind.Structure, state.TargetKind);
        Assert.Equal(0, state.DamageCapacity); Assert.Equal(0, state.FuelValue); Assert.Equal(0, state.Flammability);
        var descriptor = compiled.Registrations[0].DescriptorOverride!;
        Assert.Equal(body.BodyProfile, descriptor.BurnableProfile);
        Assert.Equal(body.ConstructionResources, descriptor.ConstructionResources);
        Assert.Equal(WildfireMaterialClass.Unknown, Assert.Single(compiled.Projections[0].Parts).MaterialClass);
        var invalid = new TimberbornInitialBodySelection(body.EntityId, TimberbornInitialAccountingBasis.NativeResourceAmounts, [], []);
        Assert.Throws<NotSupportedException>(() => Compile(body, invalid));
    }

    [Fact]
    public void KnownStoredGoodsRemainSeparateFromUnknownBodyCapacity()
    {
        var body = Body("DistrictCenter.IronTeeth",
            [new(new(TimberbornNativeInventoryRole.SimpleOutput, "SimpleOutputInventory"), true, [new("Log", 14), new("Plank", 3)])]);
        var compiled = Compile(body);
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile(compiled.Projections, []);
        Assert.Equal(3, PackedCell.Fuel(registry.ResolveCell(0).PackedDefinition));
        Assert.Equal(0, Assert.Single(compiled.CreateDamage(Grid).States).Value.DamageCapacity);
        Assert.Empty(compiled.Registrations[0].DescriptorOverride!.ResourceYields);
    }

    [Theory]
    [InlineData("LumberjackFlag.IronTeeth")]
    [InlineData("LumberjackFlag.Folktails")]
    [InlineData("GathererFlag.IronTeeth")]
    public void OnlyTheKnownStockSuppliesFuelAndSmokeAtAnInertFlag(string spec)
    {
        var body = Body(spec,
            [new(new(TimberbornNativeInventoryRole.SimpleOutput, "SimpleOutputInventory"), true, [new("Log", 20)])]);
        var compiled = Compile(body);
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile(compiled.Projections, []);
        var cell = registry.ResolveCell(0);
        Assert.Equal(2, PackedCell.Fuel(cell.PackedDefinition));
        Assert.True(cell.HasSameEntityStorageComposite);
        Assert.Equal(0, Assert.Single(compiled.CreateDamage(Grid).States).Value.DamageCapacity);
        var material = WildfireMaterialFieldState.FromMaterialProfile(cell.Profile);
        Assert.Equal(WildfireMaterialClass.Storage, material.MaterialClass);
        Assert.False(material.EmitsTaintedSmoke);
        Assert.True((material with { SoilContamination = 1 }).EmitsTaintedSmoke);
    }

    [Fact]
    public void CleanStockCannotMaskContaminatedGoodsAtAnUnknownBuilding()
    {
        var body = Body("Unknown",
            [new(new(TimberbornNativeInventoryRole.SimpleOutput, "SimpleOutputInventory"), true,
                [new("Log", 20), new("Badwater", 1)])]);
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile(Compile(body).Projections, []);
        var cell = registry.ResolveCell(0);
        Assert.Equal(2, PackedCell.Fuel(cell.PackedDefinition));
        Assert.True(WildfireMaterialFieldState.FromMaterialProfile(cell.Profile).EmitsTaintedSmoke);
    }

    [Theory]
    [InlineData("FireBell.Folktails")]
    [InlineData("MistTower.Folktails")]
    [InlineData("SmokeFan.IronTeeth")]
    public void PaidLumberDoesNotSupplyFuelToFinishedResponseBuildings(string building)
    {
        var body = ResponseBuilding(building, []);
        var compiled = Compile(body);
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile(compiled.Projections, []);
        Assert.Equal(0, PackedCell.Fuel(registry.ResolveCell(0).PackedDefinition));
        Assert.Equal(0, Assert.Single(compiled.CreateDamage(Grid).States).Value.DamageCapacity);
    }

    [Fact]
    public void WardenWaterAndPaidConstructionStockDoNotBecomeExtraFuel()
    {
        var station = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.WardenStation, "Wildfire.WardenStation");
        var site = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite");
        var body = ResponseBuilding("WardenStation.IronTeeth",
            [new(station, true, [new("Water", 20)]), new(site, false, [new("Log", 20)])]);
        var declarations = new TimberbornInventoryDeclarationCapture([new(body.EntityId, [station, site])]);
        declarations.RequireSupportedMaterialBodies([body]);
        var compiled = Compile(body);
        Assert.Equal(2, compiled.Projections[0].Parts.Count);
        Assert.All(compiled.Projections[0].Parts, part => Assert.Equal(0, part.InitialFuel));
        Assert.Equal(0, Assert.Single(compiled.CreateDamage(Grid).States).Value.DamageCapacity);
        Assert.Equal(20, body.Inventories.Single(inventory => inventory.Declaration == station).Stock[0].Amount);
    }

    [Fact]
    public void WardenWaterIsNeverSpentAsStoredFuel()
    {
        var declaration = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.WardenStation, "Wildfire.WardenStation");
        var owner = new TimberbornOwnedStorageRegistration(Guid.NewGuid(), NativeBurnTargetFamily.Structure, [declaration]);
        var inventory = new WaterInventory();
        var sink = new TimberbornOwnedStorageBurnSink(inventory, new OwnedConsequenceBatchTests.NativeFake(),
            TimberbornResourceFuelCatalog.Default, _ => owner);
        var delta = new CellDelta(0, PackedCell.Pack(15, 15, 3, 0, 1, 4), PackedCell.Pack(0, 15, 3, 0, 1, 0));
        var result = sink.ApplyOwnedConsequences(1,
            [new(TimberbornFireCellDeltaDecision.FromDelta(delta), owner.EntityId, owner.TargetKey, owner.Family)]);
        Assert.Equal(0, result.DestroyedItems);
        Assert.Equal(0, result.HazardousItems);
        Assert.Equal(20, result.NonBurnableItems);
        Assert.False(sink.HasTransientFuelCredit);
        Assert.Equal(1, inventory.Reads);
    }

    private sealed class WaterInventory : ITimberbornOwnedStorageInventoryApi
    {
        internal int Reads;
        public TimberbornOwnedInventorySnapshot Read(TimberbornOwnedStorageRegistration owner)
        {
            Reads++;
            return new(TimberbornOwnedInventoryStatus.Available,
                [new(owner.Declarations.Single(), TimberbornOwnedInventoryStatus.Available, [new("Water", 20)])]);
        }
        public TimberbornOwnedInventoryRemoval Consume(TimberbornOwnedStorageRegistration owner,
            TimberbornInventoryDeclaration declaration, TimberbornStoredGoodStack requested) =>
            throw new InvalidOperationException("Nonburnable station water must never reach native withdrawal.");
    }

    private static TimberbornInitialMaterialBody ResponseBuilding(string building, TimberbornInventoryMaterial[] inventories)
    {
        using var blueprint = FireResponseBlueprint.Open(building);
        var root = blueprint.RootElement;
        var name = root.GetProperty("TemplateSpec").GetProperty("TemplateName").GetString()!;
        var costs = root.GetProperty("BuildingSpec").GetProperty("BuildingCost").EnumerateArray()
            .Select(item => new TimberbornBurnDamageResourceStack(item.GetProperty("Id").GetString()!,
                item.GetProperty("Amount").GetInt32())).ToArray();
        Assert.Contains(costs, cost => cost.ResourceId == "Log" && cost.Amount > 0);
        return new(Guid.NewGuid(), name, TimberbornInitialBodyShape.Structure,
            [new(new(0, 0, 0), 0)], [], inventories, costs);
    }

    private static TimberbornInitialMaterialBody Body(string spec, TimberbornInventoryMaterial[] inventories) =>
        new(Guid.NewGuid(), spec, TimberbornInitialBodyShape.Structure, [new(new(0, 0, 0), 0)], [], inventories, [new("Log", 20), new("Plank", 10)]);
    private static TimberbornCompiledInitialBodies Compile(TimberbornInitialMaterialBody body,
        TimberbornInitialBodySelection? selection = null) =>
        TimberbornInitialBodyCompiler.Compile(new(Grid, [body], [], [], new(Grid, [], [], [])),
            [selection ?? TimberbornNativeInitialAccounting.Select(body)]);
}
