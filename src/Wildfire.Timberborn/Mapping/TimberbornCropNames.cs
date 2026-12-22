namespace Wildfire.Timberborn.Mapping;

internal static class TimberbornCropNames
{
    private static readonly string[] CropNameTokens =
    {
        "Canola",
        "Carrot",
        "Cassava",
        "Cattail",
        "Coffee",
        "Corn",
        "Dandelion",
        "Eggplant",
        "Kohlrabi",
        "Potato",
        "Soybean",
        "Spadderdock",
        "Sunflower",
        "Wheat",
    };

    private static readonly string[] TreeNameTokens =
    {
        "Birch",
        "ChestnutTree",
        "Mangrove",
        "Maple",
        "Oak",
        "Pine",
        "Tree",
    };

    internal static bool IsCrop(string name) =>
        CropNameTokens.Any(token => name.Contains(token, StringComparison.OrdinalIgnoreCase));

    // Crop handling also excludes stumps and unknown tree models. The fuel map
    // separately distinguishes standing trees from their leftovers.
    internal static bool IsTreeModel(string name) =>
        TreeNameTokens.Any(token => name.Contains(token, StringComparison.OrdinalIgnoreCase));

    internal static bool HasCropOrBushModel(string name) =>
        !IsTreeModel(name) && (IsCrop(name) ||
            name.Contains("Blueberry", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Bush", StringComparison.OrdinalIgnoreCase));
}
