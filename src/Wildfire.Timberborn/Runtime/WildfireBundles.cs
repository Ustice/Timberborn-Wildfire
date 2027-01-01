using System.IO;
using Timberborn.Modding;

namespace Wildfire.Timberborn.Runtime;

// A game loads one set of scripts. Unity can load them from memory, leaving
// Assembly.Location empty. The folder chosen by Timberborn is authoritative,
// including renamed, versioned and Workshop installs. Never mix two packages.
internal static class WildfireBundles
{
    private static string? _active;

    internal static string? ActiveDirectory => _active;

    internal static void Select(ModRepository mods)
    {
        _active = mods.EnabledMods.FirstOrDefault(m => m.Manifest.Id == WildfireReleaseSettings.ModId)
            ?.ModDirectory.Path;
    }

    internal static void Clear() => _active = null;

    internal static string Resolve(string name) =>
        Resolve(_active, typeof(WildfireConfigurator).Assembly.Location, name);

    internal static string Resolve(string? active, string assembly, string name)
    {
        // Standalone editor fixtures run outside Timberborn's mod repository.
        var root = active ?? (string.IsNullOrEmpty(assembly) ? null : new FileInfo(assembly).Directory?.Parent?.FullName);
        if (string.IsNullOrEmpty(root))
            throw new InvalidOperationException("Timberborn did not identify the active Wildfire folder.");
        return Path.Combine(root, TimberbornComputeShaderLoader.PrivateBundleDirectoryName, name);
    }
}
