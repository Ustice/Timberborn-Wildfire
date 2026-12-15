namespace Wildfire.Timberborn.Mapping;

internal static class TankContents
{
    internal static bool IsTank(string template) => template is
        "SmallTank.Folktails" or "MediumTank.Folktails" or "LargeTank.Folktails" or
        "SmallTank.IronTeeth" or "MediumTank.IronTeeth" or "LargeTank.IronTeeth";

    internal static bool Flares(string good) => good is "CanolaOil" or "WildfireSunflowerOil" or "Biofuel";
}
