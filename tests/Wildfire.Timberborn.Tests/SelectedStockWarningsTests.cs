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
    [InlineData("WheatFlour", "Wildfire.Stock.Explosive")]
    public void UsesCurrentFuelProfilesInsteadOfTemplateNames(string good, string? expected)
    {
        var profile = TimberbornResourceFuelCatalog.Default.Lookup(good);
        Assert.Equal(expected, SelectedStockWarnings.WarningKey(profile));
        Assert.Equal(expected == "Wildfire.Stock.Explosive", TimberbornMaterialPart.StoredGood(good).ExplosiveStock);
    }

    [Fact]
    public void BurnReviewFollowsTheExposedOwnerWhenAStockpileOverlapsDemolitionGoods()
    {
        var building = new TimberbornMaterialOwner(Guid.NewGuid(), 2, 5);
        var pile = new TimberbornMaterialOwner(Guid.NewGuid(), 3, 7);
        var recovered = new TimberbornMaterialContributor(pile,
            [TimberbornMaterialPart.RecoveredStock(), TimberbornMaterialPart.StoredGood("Fireworks")]);
        TimberbornResolvedMaterialCell Resolve(string good) => TimberbornMaterialResolver.Resolve(3,
            FireSimBaselineDefinition.Empty, [recovered, new(building,
                [TimberbornMaterialPart.Building("LargeWarehouse.Folktails"), TimberbornMaterialPart.StoredGood(good)])]);

        Assert.Null(Resolve("Log").ExplosiveStockOwner());
        Assert.Equal(new FireSimMaterialIdentity(2, 5), Resolve("WheatFlour").ExplosiveStockOwner());
        var exposed = TimberbornMaterialResolver.Resolve(3, FireSimBaselineDefinition.Empty, [recovered]);
        Assert.Equal(new FireSimMaterialIdentity(3, 7), exposed.ExplosiveStockOwner());
    }
}
