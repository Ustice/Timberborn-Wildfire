namespace Wildfire.Timberborn.Qa;

public interface ITimberbornQaInventoryAdjuster
{
    TimberbornQaInventoryAdjustmentResult AdjustInventory(string profile);
}

public sealed record TimberbornQaInventoryAdjustmentResult(
    string Profile,
    int TargetsScanned,
    int TargetsAdjusted,
    int ExplosivesAdded,
    int BadwaterAdded,
    int FertileAshAdded,
    int LogsAdded);

public static class TimberbornQaInventoryAdjustmentProfiles
{
    public const string StoredMaterials = "stored-materials";
    public const string PersistenceMatrix = "persistence-matrix";
    public const string AllConsequences = "all-consequences";

    public static readonly IReadOnlyList<string> All = new[]
    {
        StoredMaterials,
        PersistenceMatrix,
        AllConsequences,
    };

    public static bool IsKnown(string profile)
    {
        return All.Contains(profile, StringComparer.OrdinalIgnoreCase);
    }
}

public sealed class NullTimberbornQaInventoryAdjuster : ITimberbornQaInventoryAdjuster
{
    public static readonly NullTimberbornQaInventoryAdjuster Instance = new();

    private NullTimberbornQaInventoryAdjuster()
    {
    }

    public TimberbornQaInventoryAdjustmentResult AdjustInventory(string profile)
    {
        throw new InvalidOperationException(
            "QA inventory adjustment is unavailable until the Timberborn fire runtime is initialized.");
    }
}

public interface ITimberbornQaStoredMaterialStimulus
{
    TimberbornQaStoredMaterialStimulusResult QueueStoredMaterialStimulus(string target);
}

public sealed record TimberbornQaStoredMaterialStimulusResult(
    string Target,
    byte SetHeat,
    int QueuedHeatChangeCount,
    IReadOnlyList<TimberbornQaStoredMaterialStimulusQueuedTarget> Targets);

public sealed record TimberbornQaStoredMaterialStimulusQueuedTarget(
    string TargetKey,
    string TargetSpecId,
    string GoodId,
    int StockBefore,
    int CellIndex,
    int X,
    int Y,
    int Z,
    int QueuedHeatChangeCount);

public static class TimberbornQaStoredMaterialStimulusTargets
{
    public const string Explosive = "explosive";
    public const string Contaminated = "contaminated";
    public const string AllTargets = "all";

    public static readonly IReadOnlyList<string> All = new[]
    {
        Explosive,
        Contaminated,
        AllTargets,
    };

    public static bool IsKnown(string target)
    {
        return All.Contains(target, StringComparer.OrdinalIgnoreCase);
    }

    public static string Normalize(string target)
    {
        string normalized = target.Trim().ToLowerInvariant();
        return IsKnown(normalized)
            ? normalized
            : throw new ArgumentException(
                $"Stored-material QA target must be one of: {string.Join(", ", All)}.",
                nameof(target));
    }
}

public sealed class NullTimberbornQaStoredMaterialStimulus : ITimberbornQaStoredMaterialStimulus
{
    public static readonly NullTimberbornQaStoredMaterialStimulus Instance = new();

    private NullTimberbornQaStoredMaterialStimulus()
    {
    }

    public TimberbornQaStoredMaterialStimulusResult QueueStoredMaterialStimulus(string target)
    {
        throw new InvalidOperationException(
            "QA stored-material stimulus is unavailable until the Timberborn fire runtime is initialized.");
    }
}
