using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class SelectedStockWarningsTests
{
    [Theory]
    [InlineData("Water", null)]
    [InlineData("Log", null)]
    [InlineData("WildfireFoam", null)]
    [InlineData("FertileAsh", null)]
    [InlineData("ModdedOil", null)]
    [InlineData("CanolaOil", "Wildfire.Stock.Flammable")]
    [InlineData("WildfireSunflowerOil", "Wildfire.Stock.Flammable")]
    [InlineData("Biofuel", "Wildfire.Stock.Flammable")]
    [InlineData("ContaminatedAsh", "Wildfire.Stock.Contaminated")]
    [InlineData("Badwater", "Wildfire.Stock.Contaminated")]
    [InlineData("Fireworks", "Wildfire.Stock.Explosive")]
    [InlineData("Explosives", "Wildfire.Stock.Explosive")]
    [InlineData("WheatFlour", "Wildfire.Stock.Flour")]
    public void UsesCurrentFuelProfilesInsteadOfTemplateNames(string good, string? expected)
    {
        var profile = TimberbornResourceFuelCatalog.Default.Lookup(good);
        Assert.Equal(expected, SelectedStockWarnings.WarningKey(profile));
        Assert.Equal(expected is "Wildfire.Stock.Explosive" or "Wildfire.Stock.Flour", TimberbornMaterialPart.StoredGood(good).ExplosiveStock);
    }

    [Theory]
    [InlineData("SmallTank.IronTeeth", "CanolaOil", true)]
    [InlineData("LargeTank.Folktails", "WildfireSunflowerOil", true)]
    [InlineData("MediumTank.Folktails", "Biofuel", true)]
    [InlineData("SmallTank.Folktails", "Water", false)]
    [InlineData("Gristmill.Folktails", "WildfireSunflowerOil", false)]
    public void OilMustShareTheExposedTankBody(string building, string good, bool warning)
    {
        var owner = new TimberbornMaterialOwner(Guid.NewGuid(), 1, 1);
        var parts = new[] { TimberbornMaterialPart.Building(building), TimberbornMaterialPart.StoredGood(good) };
        var cell = TimberbornMaterialResolver.Resolve(0, FireSimBaselineDefinition.Empty, [new(owner, parts)]);
        Assert.Equal(warning, cell.ReviewBurnMaterial(0, (_, _) => true).OilTank);
        Assert.False(cell.ReviewBurnMaterial(0, (_, _) => false).OilTank);
        parts[0] = TimberbornMaterialPart.Building(building + "(Clone)");
        var instance = TimberbornMaterialResolver.Resolve(0, FireSimBaselineDefinition.Empty, [new(owner, parts)]);
        Assert.Equal(warning, instance.ReviewBurnMaterial(0, (_, _) => true).OilTank);
        Assert.False(TankContents.IsTankBody(building + "(Clone)(Clone)"));
        var key = SelectedStockWarnings.WarningKey(TimberbornResourceFuelCatalog.Default.Lookup(good), TankContents.IsTank(building));
        Assert.Equal(warning, key == "Wildfire.Stock.OilTank");
    }

    [Fact]
    public void BurnReviewFollowsTheExposedOwnerWhenAStockpileOverlapsDemolitionGoods()
    {
        var building = new TimberbornMaterialOwner(Guid.NewGuid(), 2, 5);
        var pile = new TimberbornMaterialOwner(Guid.NewGuid(), 3, 7);
        var recovered = new TimberbornMaterialContributor(pile,
            [TimberbornMaterialPart.RecoveredStock(), TimberbornMaterialPart.StoredGood("Fireworks")]);
        TimberbornResolvedMaterialCell Resolve(params string[] goods) => TimberbornMaterialResolver.Resolve(3,
            FireSimBaselineDefinition.Empty, [recovered, new(building,
                [TimberbornMaterialPart.Building("LargeWarehouse.Folktails"), .. goods.Select(TimberbornMaterialPart.StoredGood)])]);

        static bool Building(int cell, FireSimMaterialIdentity owner) => cell == 3 && owner == new FireSimMaterialIdentity(2, 5);
        const uint clean = 0x00500f05;
        Assert.Equal(new BurnMaterial(clean, false), Resolve("Log").ReviewBurnMaterial(clean, Building));
        var mixed = Resolve("WheatFlour", "ContaminatedAsh");
        Assert.Equal(new BurnMaterial(clean, true, true), mixed.ReviewBurnMaterial(clean, Building));
        Assert.Equal(new BurnMaterial(clean, false), mixed.ReviewBurnMaterial(clean, (_, _) => false));
        var exposed = TimberbornMaterialResolver.Resolve(3, FireSimBaselineDefinition.Empty, [recovered]);
        Assert.Equal(new BurnMaterial(clean, true), exposed.ReviewBurnMaterial(clean,
            (cell, owner) => cell == 3 && owner == new FireSimMaterialIdentity(3, 7)));
    }
}
