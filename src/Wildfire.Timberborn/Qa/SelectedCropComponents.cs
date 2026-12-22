using System.Globalization;
using System.Reflection;
using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

// Only the empty-registry QA fallback infers targets from component shapes.
// Normal settlement registration reads typed Timberborn yielders.
internal static class SelectedCropComponents
{
    internal static TimberbornLiveCropBurnDamageTargets CollectSelectedObject(
        FireGrid grid,
        string stableId,
        string blockObjectName,
        IEnumerable<object> components,
        IReadOnlyList<TimberbornCellCoordinates> ownedCells)
    {
        if (components is null) throw new ArgumentNullException(nameof(components));

        var candidate = ReadCandidate(stableId, blockObjectName, components.ToArray(), ownedCells);
        return TimberbornLiveCropBurnDamageTargetCollector.CollectCandidates(
            grid, candidate is { } plant ? new[] { plant } : Array.Empty<TimberbornLiveCropBurnDamageCandidate>());
    }

    private static TimberbornLiveCropBurnDamageCandidate? ReadCandidate(
        string stableId,
        string blockObjectName,
        IReadOnlyList<object> components,
        IReadOnlyList<TimberbornCellCoordinates> ownedCells)
    {
        if (string.IsNullOrWhiteSpace(stableId) ||
            string.IsNullOrWhiteSpace(blockObjectName) ||
            TimberbornCropNames.IsTreeModel(blockObjectName) ||
            components.Any(IsTreeComponent))
        {
            return null;
        }

        var selected = components
            .Select(component => ReadCandidateYield(component, blockObjectName))
            .OfType<CandidateYield>()
            .OrderByDescending(yield => yield.Source == TimberbornLiveYieldSource.Gatherable)
            .ThenByDescending(yield => TimberbornCropBurnTargetClassifier.IsKnownHarvestableResource(yield.ResourceId))
            .FirstOrDefault();

        return selected is null ? null : new TimberbornLiveCropBurnDamageCandidate(
            stableId, blockObjectName, selected.ResourceId, selected.Amount, ownedCells, selected.Source);
    }

    private static CandidateYield? ReadCandidateYield(object component, string blockObjectName)
    {
        string componentName = component.GetType().FullName ?? component.GetType().Name;
        TimberbornLiveYieldSource source = SelectYieldSource(componentName, blockObjectName);
        if (source == TimberbornLiveYieldSource.Cuttable && !TimberbornCropNames.IsCrop(blockObjectName))
        {
            return null;
        }

        object? yielder = ReadProperty(component, "Yielder");
        object? yield = yielder is null
            ? ReadProperty(component, "Yield")
            : ReadProperty(yielder, "Yield") ?? ReadProperty(ReadProperty(yielder, "YielderSpec"), "Yield");
        if (yield is null)
        {
            return null;
        }

        var (resourceId, amount) = ReadYield(yield);
        return string.IsNullOrWhiteSpace(resourceId) || amount <= 0
            ? null
            : new CandidateYield(resourceId, amount, source);
    }

    internal static (string ResourceId, int Amount) ReadYield(object yield)
    {
        var id = ReadProperty(yield, "GoodId") ?? ReadProperty(yield, "Id");
        return (Convert.ToString(id, CultureInfo.InvariantCulture) ?? "",
            ConvertToNonNegativeInt(ReadProperty(yield, "Amount")));
    }

    internal static object? ReadProperty(object? value, string propertyName)
    {
        if (value is null)
        {
            return null;
        }

        try
        {
            return value
                .GetType()
                .GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public)
                ?.GetValue(value);
        }
        catch
        {
            return null;
        }
    }

    private static int ConvertToNonNegativeInt(object? value)
    {
        try
        {
            return value is null
                ? 0
                : Math.Max(0, Convert.ToInt32(value, CultureInfo.InvariantCulture));
        }
        catch
        {
            return 0;
        }
    }

    private static TimberbornLiveYieldSource SelectYieldSource(string componentName, string blockObjectName)
    {
        if (componentName.Contains("Gatherable", StringComparison.OrdinalIgnoreCase))
        {
            return TimberbornLiveYieldSource.Gatherable;
        }

        if (componentName.Contains("Cuttable", StringComparison.OrdinalIgnoreCase))
        {
            return TimberbornLiveYieldSource.Cuttable;
        }

        return TimberbornCropNames.IsCrop(blockObjectName)
            ? TimberbornLiveYieldSource.Crop
            : TimberbornLiveYieldSource.CropOrHarvestable;
    }

    private static bool IsTreeComponent(object component)
    {
        string componentName = component.GetType().FullName ?? component.GetType().Name;
        return componentName.Contains("TreeComponent", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record CandidateYield(
        string ResourceId,
        int Amount,
        TimberbornLiveYieldSource Source);
}
