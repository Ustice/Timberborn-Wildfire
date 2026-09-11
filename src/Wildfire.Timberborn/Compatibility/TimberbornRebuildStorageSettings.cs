using Timberborn.BlockSystem;
using Timberborn.Hauling;
using Timberborn.InventorySystem;
using Timberborn.StockpilePrioritySystem;

namespace Wildfire.Timberborn.Compatibility;

internal enum TimberbornRebuildStorageMode { Accept, Empty, Obtain, Supply }

/// <summary>Empty storage preferences, with no transfer of goods or fractional fire credit.</summary>
internal sealed record TimberbornRebuildStorageSettings(string? Good, bool Prioritized,
    TimberbornRebuildStorageMode Mode)
{
    internal static TimberbornRebuildStorageSettings Capture(BlockObject source)
    {
        var allower = source.GetComponent<SingleGoodAllower>();
        var hauling = source.GetComponent<HaulPrioritizable>();
        var priority = source.GetComponent<StockpilePriority>();
        if (allower is null || hauling is null || priority is null)
            throw new NotSupportedException("Native reconstruction requires complete storage preferences.");
        var mode = (priority.IsAcceptActive, priority.IsEmptyActive, priority.IsObtainActive, priority.IsSupplyActive) switch
        {
            (true, false, false, false) => TimberbornRebuildStorageMode.Accept,
            (false, true, false, false) => TimberbornRebuildStorageMode.Empty,
            (false, false, true, false) => TimberbornRebuildStorageMode.Obtain,
            (false, false, false, true) => TimberbornRebuildStorageMode.Supply,
            _ => throw new InvalidOperationException("Native storage priority is not one settled mode."),
        };
        return new(allower.HasAllowedGood ? allower.AllowedGood : null, hauling.Prioritized, mode);
    }

    internal void ApplyTo(BlockObject target)
    {
        var allower = target.GetComponent<SingleGoodAllower>();
        if (Good is null) allower.Disallow(); else allower.Allow(Good);
        target.GetComponent<HaulPrioritizable>().Prioritized = Prioritized;
        var priority = target.GetComponent<StockpilePriority>();
        switch (Mode)
        {
            case TimberbornRebuildStorageMode.Accept: priority.Accept(); break;
            case TimberbornRebuildStorageMode.Empty: priority.Empty(); break;
            case TimberbornRebuildStorageMode.Obtain: priority.Obtain(); break;
            case TimberbornRebuildStorageMode.Supply: priority.Supply(); break;
            default: throw new InvalidOperationException("Unknown retained storage mode.");
        }
        if (Capture(target) != this)
            throw new InvalidOperationException("Replacement storage rejected a retained player preference.");
    }
}
