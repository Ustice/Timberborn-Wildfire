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
    }
}
