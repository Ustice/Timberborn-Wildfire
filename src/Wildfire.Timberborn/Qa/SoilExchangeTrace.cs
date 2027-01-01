#if WILDFIRE_STEP_MESSAGES
using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

// Local verification only. Describe the accepted plan, never the speculative
// worker preview. Omit any site with liquid, including ambiguous surface film.
internal static class SoilExchangeTrace
{
    internal static string Describe(FireSimSnapshot before, TimberbornInitialEnvironmentCapture field,
        IReadOnlyList<FireSimChange> changes)
    {
        List<string>? records = null;
        foreach (var change in changes)
        {
            int i = change.CellIndex;
            if (change.SetWater is not { } water || field.HasLiquidAt(i)) continue;
            // Avoid unbounded log lines on other colonies. Never report a partial list.
            if (records?.Count == 32) return "overflow";
            byte soil = TimberbornTerrainAdapter.QuantizeSoilMoisture(field.SoilMoistureAt(i));
            (records ??= new()).Add($"{i}:{before.TargetIds[i]}:{before.Cells[i]}:{soil}:{water}");
        }
        return records is null ? "none" : string.Join(",", records);
    }
}
#endif
