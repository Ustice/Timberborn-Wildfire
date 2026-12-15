namespace Wildfire.Timberborn.Mapping;

internal static class TankContents
{
    private static readonly string[] Templates =
    {
        "SmallTank.Folktails", "MediumTank.Folktails", "LargeTank.Folktails",
        "SmallTank.IronTeeth", "MediumTank.IronTeeth", "LargeTank.IronTeeth"
    };

    internal static bool IsTank(string template) => Array.IndexOf(Templates, template) >= 0;

    // Material witnesses retain the Unity instance name. Never rewrite its saved identity.
    internal static bool IsTankBody(string name)
    {
        foreach (string template in Templates)
            if (TimberbornMaterialName.MatchesTemplate(name, template)) return true;
        return false;
    }

    internal static bool Flares(string good) => good is "CanolaOil" or "WildfireSunflowerOil" or "Biofuel";
}
