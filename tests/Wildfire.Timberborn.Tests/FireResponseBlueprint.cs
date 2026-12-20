using System.Text.Json;

namespace Wildfire.Timberborn.Tests;

internal static class FireResponseBlueprint
{
    internal static JsonDocument Open(string building)
    {
        for (var root = new DirectoryInfo(AppContext.BaseDirectory); root != null; root = root.Parent)
        {
            string path = Path.Combine(root.FullName, "src/Wildfire.Timberborn/Data/Buildings/FireResponse",
                building + ".blueprint.json");
            if (File.Exists(path)) return JsonDocument.Parse(File.ReadAllText(path));
        }
        throw new FileNotFoundException($"Missing Wildfire blueprint for {building}.");
    }
}
