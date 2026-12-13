using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class MaterialProjectionCompilerTests
{
    [Fact]
    public void FullShowerProjectsOneSoapMaterialAndAnEmptyDishProjectsNone()
    {
        TimberbornMaterialProjection Project(int bars) => TimberbornMaterialProjectionCompiler.Compile(
            new TimberbornInitialMaterialBody(Guid.NewGuid(), "Shower.Folktails",
                TimberbornInitialBodyShape.Structure, [new(new(0, 0, 0), 0)], [],
                [new(new(TimberbornNativeInventoryRole.SoapDish, "Wildfire.SoapDish"), true,
                    bars == 0 ? [] : [new("WildfireSoap", bars)])], []));
        var shower = TimberbornMaterialPart.Building("Shower.Folktails");
        Assert.Equal(new[] { shower, TimberbornMaterialPart.StoredGood("WildfireSoap") }, Project(4).Parts);
        Assert.Equal(new[] { shower }, Project(0).Parts);
    }

    [Fact]
    public void PaidConstructionStockDoesNotCreateASecondMaterialPart()
    {
        var body = new TimberbornInitialMaterialBody(Guid.NewGuid(), "SmallWarehouse.Folktails",
            TimberbornInitialBodyShape.Stockpile, [new(new(0, 0, 0), 0)], [],
            [new(new(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite"), false, [new("Log", 3)]),
             new(new(TimberbornNativeInventoryRole.Stockpile, "Stockpile"), true, [new("Explosives", 3)])], [new("Log", 3)]);
        var projection = TimberbornMaterialProjectionCompiler.Compile(body);
        Assert.Equal(new[] { TimberbornMaterialPart.Building(body.SpecId), TimberbornMaterialPart.StoredGood("Explosives") }, projection.Parts);
        Assert.Equal(3, body.Inventories.Single(inventory => inventory.Declaration.Role == TimberbornNativeInventoryRole.ConstructionSite).Stock[0].Amount);
    }

    [Fact]
    public void PodProjectsPhysicalNutrientsOnlyOnceWithoutReusingConstructionStock()
    {
        var body = new TimberbornInitialMaterialBody(Guid.NewGuid(), "BreedingPod.IronTeeth",
            TimberbornInitialBodyShape.Structure, [new(new(0, 0, 0), 0)], [],
            [new(new(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite"), false, [new("Log", 3)]),
             new(new(TimberbornNativeInventoryRole.BreedingPod, "BreedingPod"), true, [new("Water", 2), new("Berries", 2)])],
            [new("Log", 3)]);
        var projection = TimberbornMaterialProjectionCompiler.Compile(body);
        Assert.Equal(new[] { TimberbornMaterialPart.Building(body.SpecId), TimberbornMaterialPart.StoredGood("Berries"),
            TimberbornMaterialPart.StoredGood("Water") }, projection.Parts);
    }

    [Fact]
    public void RemainingYieldAndAccountingAvailabilityDoNotReconstructMaterialDefinition()
    {
        var id = Guid.NewGuid();
        var footprint = new[] { new TimberbornMaterialFootprintSlot(new(0, 0, 0), 1) };
        TimberbornInitialMaterialBody Body(int quantity, bool enabled) => new(id, "BlueberryBush",
            TimberbornInitialBodyShape.Vegetation, footprint,
            [new(TimberbornCapturedYieldRole.Gatherable, "Gatherable", "Berries", quantity, "Berries", 3, false, enabled)], [], null);
        var before = TimberbornMaterialProjectionCompiler.Compile(Body(3, true));
        var after = TimberbornMaterialProjectionCompiler.Compile(Body(0, false));
        Assert.Equal(before.Parts, after.Parts);
        Assert.Equal(footprint, after.Footprint);
        Assert.Equal(WildfireMaterialClass.Vegetation, Assert.Single(after.Parts).MaterialClass);
        Assert.Equal(1, after.Parts[0].InitialFuel);
        // Whether this disabled owner may contribute now is a lifecycle admission decision, not a
        // reason for the pure definition compiler to mint depleted or refilled material history.
    }

    [Fact]
    public void PhysicalStockRemainsSeparateFromConstructionAndNoSelectionCanHideIt()
    {
        var body = new TimberbornInitialMaterialBody(Guid.NewGuid(), "SmallWarehouse.Folktails",
            TimberbornInitialBodyShape.Stockpile, [new(new(0, 0, 0), 0)], [],
            [new(new(TimberbornNativeInventoryRole.Stockpile, "Stockpile"), false, [new("Log", 2)])], [new("Log", 3)]);
        var projection = TimberbornMaterialProjectionCompiler.Compile(body);
        Assert.Contains(TimberbornMaterialPart.Building(body.SpecId), projection.Parts);
        Assert.Contains(TimberbornMaterialPart.StoredGood("Log"), projection.Parts);
        Assert.Equal(3, Assert.Single(body.ConstructionResources!).Amount);
        Assert.Equal(2, Assert.Single(body.Inventories[0].Stock).Amount);
    }
}
