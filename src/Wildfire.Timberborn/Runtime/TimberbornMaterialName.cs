namespace Wildfire.Timberborn.Runtime;

/// <summary>Only classifications derived from the immutable spec name. Recheck components and
/// the actual leftover model on every observation, even when the name is unchanged.</summary>
internal readonly record struct TimberbornMaterialName(bool WaterSource, bool Infrastructure, bool Tree,
    TimberbornInitialBodyShape NaturalShape)
{
    // Native observations run synchronously. Bound the working set even for mods generating unique names.
    [ThreadStatic] private static Dictionary<string, TimberbornMaterialName>? _names;

    // A Unity instance can carry a clone suffix which also appears in saved
    // material evidence. Keep that exact spelling when a live template confirms it.
    internal static bool MatchesTemplate(string name, string template)
    {
        const string suffix = "(Clone)";
        return !string.IsNullOrEmpty(template) && (name == template ||
            name.Length == template.Length + suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal) &&
            name.StartsWith(template, StringComparison.Ordinal));
    }

    internal static TimberbornMaterialName Read(string name)
    {
        var names = _names ??= new(StringComparer.Ordinal);
        if (names.TryGetValue(name, out var result)) return result;
        var profile = TimberbornBurnableCatalog.Default.Lookup(name);
        var natural = profile.Known ? profile.Type switch
        {
            "crop" => TimberbornInitialBodyShape.Crop,
            "bush" => TimberbornInitialBodyShape.Vegetation,
            _ => TimberbornInitialBodyShape.Unknown
        } : TimberbornInitialBodyShape.Unknown;
        result = new(TimberbornEntityComponentCells.IsWaterSourceName(name) || TimberbornEntityComponentCells.IsBadwaterSourceName(name),
            TimberbornEntityComponentCells.IsInfrastructureName(name), TimberbornEntityComponentCells.IsTreeName(name), natural);
        if (names.Count < 512) names.Add(name, result);
        return result;
    }
}
