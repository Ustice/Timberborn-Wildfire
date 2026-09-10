using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeNaturalIgnitionSourceTests
{
    [Theory]
    [InlineData("Grill.Folktails", true)]
    [InlineData("Bakery.Folktails", true)]
    [InlineData("Smelter.Folktails", true)]
    [InlineData("Smelter.IronTeeth", true)]
    [InlineData("Lodge.Folktails", false)]
    [InlineData("Warehouse.Folktails", false)]
    [InlineData("FireBell.Folktails", false)]
    [InlineData("WorkshopNamedGrill.Folktails", false)]
    [InlineData("Grill.ModdedFaction", false)]
    public void OnlyVerifiedFuelUsingTemplatesEnterBuildingRegistry(string name, bool expected)
    {
        using var native = new NativeManagedTestContext();
        var type = native.LoadMod().GetType("Wildfire.Timberborn.Ignition.NaturalIgnitionSource")!;
        Assert.Equal(expected, type.GetMethod("IsFireUsingTemplate", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [name]));
    }
}
