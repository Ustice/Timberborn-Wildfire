using Wildfire.Core;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;

namespace Wildfire.Timberborn.Qa;

// Placed dynamite, detonators and tunnels are found through native APIs.
// They need neither a damage ledger nor an imported material cell.
internal readonly record struct QaPlacedTargets(
    ITimberbornExplosiveInfrastructureTargetApi? Explosives,
    ITimberbornDetonatorFireSafetyTargetApi? Detonators,
    ITimberbornTunnelFireTargetApi? Tunnels)
{
    internal TimberbornQaDirectConsequenceTarget Find(FireGrid grid, string selector, ITimberbornFireLogSink log)
    {
        Func<int, string?> lookup = selector switch
        {
            Selectors.Dynamite when Explosives is { } explosives => i =>
                explosives.ResolveTarget(new(i, Tick: 0, Heat: QaIgnitionHeat, IsBurning: true))?.StableId,
            Selectors.Detonator when Detonators is { } detonators => i =>
                PlacedId(detonators.ResolveTarget(new(i, Tick: 0, Heat: QaIgnitionHeat, IsBurning: true))?.StableId,
                    TimberbornDetonatorFireSafetyStableIds.UnavailablePrefix),
            Selectors.Tunnel when Tunnels is { } tunnels => i =>
                PlacedId(tunnels.ResolveTarget(new(i, Tick: 0, Heat: QaIgnitionHeat, IsBurning: true))?.StableId,
                    "tunnel-unavailable:"),
            Selectors.Dynamite => throw new InvalidOperationException(
                "QA dynamite stimulus requires the explosive infrastructure target API."),
            Selectors.Detonator => throw new InvalidOperationException(
                "QA detonator stimulus requires the detonator fire-safety target API."),
            Selectors.Tunnel => throw new InvalidOperationException(
                "QA tunnel stimulus requires the tunnel fire target API."),
            _ => throw new ArgumentException($"Unsupported direct consequence QA selector '{selector}'.", nameof(selector)),
        };

        // Native targets can be absent from the import. Walking the grid in
        // index order already visits every imported cell, exactly once.
        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            string? id;
            try
            {
                id = lookup(cell);
            }
            catch (Exception exception)
            {
                log.Warning(
                    "wildfire_timberborn_qa_direct_consequence_target_unresolved " +
                    $"selector={TimberbornLog.FormatToken(selector)} " +
                    $"cell_index={cell} " +
                    $"exception_type={exception.GetType().Name}");
                continue;
            }

            if (id is null) continue;
            var (x, y, z) = grid.FromIndex(cell);
            ushort initial = PackedCell.Pack(fuel: QaIgnitionFuel, heat: 0, flammability: QaIgnitionFlammability,
                water: QaIgnitionWater, terrain: QaIgnitionTerrain, burningLevel: 0);
            return new(selector, id, cell, x, y, z, initial, ScannedCellCount: cell + 1);
        }

        throw new InvalidOperationException($"No placed Timberborn target was found for QA selector '{selector}'.");
    }

    private static string? PlacedId(string? id, string unavailablePrefix) =>
        id is null || id.StartsWith(unavailablePrefix, StringComparison.Ordinal) ? null : id;
}
