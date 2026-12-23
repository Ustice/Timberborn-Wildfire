using Material = Wildfire.Core.WildfireMaterialClass;

namespace Wildfire.Timberborn.Qa;

internal enum QaDeltaSource { Imported, SelectedTree, Plants, Beaver, Damage, Placed }

public static class TimberbornQaFieldTargetSelectors
{
    public const string Default = "burnable";
    public const string Tree = "tree";
    public const string ContaminatedTree = "contaminated-tree";
    public const string TaintedAsh = "tainted-ash";
    public const string SelectedTree = "selected-tree";
    public const string CenterTree = "center-tree";
    public const string BeaverExposure = "beaver-exposure";
    public const string ToxicBeaverExposure = "toxic-beaver-exposure";
    public const string Vegetation = "vegetation";
    public const string Crop = "crop";
    public const string Bush = "bush";
    public const string Storage = "storage";
    public const string Building = "building";
    public const string Lodge = "lodge";
    public const string DistrictCenter = "district-center";
    public const string Infrastructure = "infrastructure";
    public const string Dynamite = "dynamite";
    public const string Detonator = "detonator";
    public const string Tunnel = "tunnel";
    public const string PathInfrastructure = "path-infrastructure";
    public const string PowerInfrastructure = "power-infrastructure";
    public const string WaterInfrastructure = "water-infrastructure";

    // Delta probes can use native targets. Suppression always works from
    // the import, even for names shared with a live probe such as "building".
    private static readonly Dictionary<string, (QaDeltaSource Source, Func<Material, bool> Matches)> Targets =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [Default] = (QaDeltaSource.Plants, static _ => true),
            [Crop] = (QaDeltaSource.Plants, static m => m == Material.Crop),
            [Bush] = (QaDeltaSource.Plants, static m => m is Material.Vegetation or Material.Crop),
            [Tree] = (QaDeltaSource.Imported, IsTree),
            [CenterTree] = (QaDeltaSource.Imported, IsTree),
            [ContaminatedTree] = (QaDeltaSource.Imported, IsTree),
            [SelectedTree] = (QaDeltaSource.SelectedTree, IsTree),
            [Vegetation] = (QaDeltaSource.Imported, static m => m == Material.Vegetation),
            [TaintedAsh] = (QaDeltaSource.Imported, static m => m is Material.Tree or Material.Vegetation or Material.Crop),
            [Storage] = (QaDeltaSource.Damage, static m => m == Material.Storage),
            [Building] = (QaDeltaSource.Damage, IsBuilding),
            [Lodge] = (QaDeltaSource.Damage, IsBuilding),
            [DistrictCenter] = (QaDeltaSource.Damage, IsBuilding),
            [Infrastructure] = (QaDeltaSource.Damage, IsInfrastructure),
            [PathInfrastructure] = (QaDeltaSource.Damage, IsInfrastructure),
            [PowerInfrastructure] = (QaDeltaSource.Damage, IsInfrastructure),
            [WaterInfrastructure] = (QaDeltaSource.Damage, IsInfrastructure),
            [BeaverExposure] = (QaDeltaSource.Beaver, NoImportedCell),
            [ToxicBeaverExposure] = (QaDeltaSource.Beaver, NoImportedCell),
            [Dynamite] = (QaDeltaSource.Placed, NoImportedCell),
            [Detonator] = (QaDeltaSource.Placed, NoImportedCell),
            [Tunnel] = (QaDeltaSource.Placed, NoImportedCell),
        };

    private static bool IsTree(Material material) => material == Material.Tree;
    private static bool IsBuilding(Material material) => material == Material.Building;
    private static bool IsInfrastructure(Material material) => material == Material.Infrastructure;
    private static bool NoImportedCell(Material _) => false;

    public static bool IsKnown(string selector) => selector is not null && Targets.ContainsKey(selector);

    public static string Normalize(string selector)
    {
        string normalized = selector.Trim().ToLowerInvariant();
        return IsKnown(normalized)
            ? normalized
            : throw new ArgumentException(
                $"QA field target selector must be one of: {string.Join(", ", Targets.Keys.OrderBy(static value => value))}.",
                nameof(selector));
    }

    internal static QaDeltaSource Source(string selector) => Targets[selector].Source;
    internal static Func<Material, bool> MaterialFilter(string selector) => Targets[selector].Matches;

    public static bool Matches(Material materialClass, string selector) =>
        Targets[Normalize(selector)].Matches(materialClass);

    public static bool IsBurnDamageProbeSelector(string selector) =>
        Source(Normalize(selector)) == QaDeltaSource.Damage;

    public static bool IsDirectConsequenceTargetSelector(string selector) =>
        Source(Normalize(selector)) == QaDeltaSource.Placed;
}
