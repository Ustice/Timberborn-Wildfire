using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

internal static class TimberbornInitialSimulationAssembly
{
    internal static FireSimSnapshot Build(TimberbornNativeMaterialRegistry registry,
        TimberbornInitialEnvironmentProjection environment, TimberbornInitialOwnedPlan plan)
    {
        var grid = environment.MaterialBaseline.Grid;
        if (registry.Grid != grid) throw new ArgumentException("Initial material and environment grids differ.");
        var cells = new ushort[grid.CellCount]; var companions = new uint[grid.CellCount];
        var targets = new uint[grid.CellCount]; var slots = new uint[grid.CellCount];
        var known = new HashSet<FireSimMaterialIdentity>();

        // Most cells have no contributors. The canonical baseline already
        // contains both material words, including any exposed water or soil.
        for (int cell = 0; cell < cells.Length; cell++)
        {
            var baseline = registry.GetBaselineDefinition(cell);
            cells[cell] = checked((ushort)baseline.PackedMaterial);
            companions[cell] = baseline.CompanionMaterial;
        }

        // Only visible owners start with an active slot. A depleted pile
        // can have a registry entry while leaving the baseline exposed.
        foreach (var (cell, resolved) in registry.DesiredCells)
        {
            if (resolved.Owner is not { } owner) continue;
            cells[cell] = resolved.PackedDefinition;
            companions[cell] = WildfireMaterialFieldState.FromMaterialProfile(resolved.Profile).Pack();
            targets[cell] = owner.TargetId;
            slots[cell] = owner.SlotId;
            known.Add(new(owner.TargetId, owner.SlotId));
        }
        environment.ApplyInitialFields(cells, companions);
        return FireSimSnapshotValidation.ValidateAndClone(new(FireSimSnapshot.CurrentVersion, grid, 0, plan.Parameters, plan.Seed,
            cells, new uint[grid.CellCount], companions, targets, slots,
            new(0, known.OrderBy(identity => identity.TargetId).ThenBy(identity => identity.SlotId).ToArray(), Array.Empty<FireSimMaterialArchiveSnapshot>()),
            Array.Empty<FireSimChange>()));
    }
}
