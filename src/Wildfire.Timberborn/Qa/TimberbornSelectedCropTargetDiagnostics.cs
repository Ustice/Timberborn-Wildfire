using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

public sealed record TimberbornSelectedCropTargetDiagnostics(
    string SelectionState,
    string SelectedObjectType,
    string SelectedObjectName,
    string BlockObjectName,
    int ComponentCount,
    string ComponentTypes,
    int OccupiedCellCount,
    int OccupiedInGridCellCount,
    string YieldDebug,
    string FailureReason)
{
    public static readonly TimberbornSelectedCropTargetDiagnostics Empty = new(
        "not_checked",
        "",
        "",
        "",
        0,
        "",
        0,
        0,
        "",
        "");

    public static TimberbornSelectedCropTargetDiagnostics DescribeSelection(
        string selectionState,
        string selectedObjectType,
        string selectedObjectName,
        string? blockObjectName,
        IEnumerable<object> components,
        IEnumerable<TimberbornCellCoordinates> occupiedCells,
        FireGrid grid,
        string? failureReason = null)
    {
        var componentArray = components?.ToArray() ?? Array.Empty<object>();
        int occupiedCount = 0;
        int inGridCount = 0;
        foreach (var cell in occupiedCells ?? Array.Empty<TimberbornCellCoordinates>())
        {
            occupiedCount++;
            if (cell.IsInside(grid)) inGridCount++;
        }

        return new TimberbornSelectedCropTargetDiagnostics(
            selectionState,
            selectedObjectType,
            selectedObjectName,
            blockObjectName ?? "",
            componentArray.Length,
            JoinDebugTokens(componentArray
                .Select(static component => component.GetType().FullName ?? component.GetType().Name)
                .Distinct(StringComparer.Ordinal)
                .Take(16)),
            occupiedCount,
            inGridCount,
            JoinDebugTokens(componentArray
                .SelectMany(DescribeYieldDebug)
                .Distinct(StringComparer.Ordinal)
                .Take(12)),
            failureReason ?? "");
    }

    private static IEnumerable<string> DescribeYieldDebug(object component)
    {
        var source = component.GetType().FullName ?? component.GetType().Name;
        var visited = new HashSet<object>();
        object? current = component;
        for (int depth = 0; depth <= 3 && current is not null && visited.Add(current); depth++)
        {
            var yield = SelectedCropComponents.ReadProperty(current, "Yield");
            if (yield is not null && !ReferenceEquals(yield, current))
            {
                var (resourceId, amount) = SelectedCropComponents.ReadYield(yield);
                if (!string.IsNullOrWhiteSpace(resourceId) || amount > 0)
                {
                    yield return $"{source}:{yield.GetType().Name}:{SafeToken(resourceId)}:{amount}";
                }
            }

            current = SelectedCropComponents.ReadProperty(current, "Yielder") ??
                SelectedCropComponents.ReadProperty(current, "YielderSpec");
            if (current is null) yield break;
            source += $":{current.GetType().Name}";
        }
    }

    private static string JoinDebugTokens(IEnumerable<string> tokens)
    {
        return string.Join("|", tokens.Where(static token => !string.IsNullOrWhiteSpace(token)));
    }

    private static string SafeToken(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "unknown"
            : value.Replace(' ', '_').Replace('"', '\'');
    }
}
