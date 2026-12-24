using Wildfire.Core;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;

namespace Wildfire.Timberborn.Qa;

// Resolve registered owners against the import for this command.
internal static class TimberbornQaTargetSelector
{
    internal static CropExposureTarget? FindCropDeltaStimulusTarget(
        FireGrid grid,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>? burnDamageTargets,
        TimberbornQaSelectedCropTarget? selectedCropTarget)
    {
        var cells = new HashSet<int>();
        int crops = 0;
        foreach (var state in burnDamageTargets?.Values ?? Enumerable.Empty<TimberbornBurnDamageTargetState>())
        {
            if (!TimberbornCropBurnTargetClassifier.IsCropOrHarvestable(state)) continue;
            crops++;
            foreach (int cell in state.OwnedCellIndices)
            {
                if ((uint)cell < (uint)grid.CellCount) cells.Add(cell);
            }
        }

        int? cellIndex = selectedCropTarget is { } selected
            ? grid.ToIndex(selected.X, selected.Y, selected.Z)
            : NearestCropCell(grid, cells);
        return cellIndex is int index
            ? new(index, selectedCropTarget?.TargetSource ?? "registered_crop_target",
                burnDamageTargets?.Count ?? 0, crops, cells.Count)
            : null;
    }

    // FireGrid indexes X fastest, then Y, then Z. A smaller index breaks
    // distance ties in Z, Y, X order, regardless of the registration order.
    private static int? NearestCropCell(FireGrid grid, IEnumerable<int> cells)
    {
        (int Distance, int Cell)? best = null;
        foreach (int cell in cells)
        {
            if ((uint)cell >= (uint)grid.CellCount) continue;
            var (x, y, z) = grid.FromIndex(cell);
            int distance = Math.Abs(x - grid.Width / 2) + Math.Abs(y - grid.Height / 2) + Math.Abs(z - grid.Depth / 2);
            var rank = (distance, cell);
            if (best is null || rank.CompareTo(best.Value) < 0) best = rank;
        }

        return best?.Cell;
    }

    internal static TimberbornQaBurnDamageProbeTarget FindBurnDamageProbeTarget(
        this QaImportedTargets imported,
        FireGrid grid,
        string selector,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>? burnDamageTargets)
    {
        if (burnDamageTargets is null || burnDamageTargets.Count == 0)
        {
            throw new InvalidOperationException(
                $"QA burn-damage selector '{selector}' requires registered TWF-075 burn-damage targets.");
        }

        bool preferCapacity = selector is Selectors.Building or Selectors.Lodge;
        var candidates = burnDamageTargets.Values
            .Where(state => state.OwnedCellIndices.Count > 0 && CanProbe(selector, state))
            .OrderByDescending(state => preferCapacity ? state.RemainingCapacity : 0)
            .ThenBy(state => state.TargetKey.StableId, StringComparer.Ordinal)
            .ThenBy(state => state.SpecId, StringComparer.Ordinal);

        foreach (var state in candidates)
        {
            foreach (int cell in state.OwnedCellIndices.OrderBy(index => index))
            {
                if ((uint)cell >= (uint)grid.CellCount) continue;
                var field = imported.At(cell);
                if (selector == Selectors.Lodge && field is null) continue;
                return Probe(state, field ?? CreateSyntheticBurnDamageFieldTarget(grid, state, cell));
            }
        }

        throw new InvalidOperationException(
            $"No TWF-075 burn-damage owned target was found for QA selector '{selector}'.");
    }

    internal static (TimberbornQaBurnDamageProbeTarget Probe, string Source) FindCropBurnDamageProbeTarget(
        this QaImportedTargets imported,
        FireGrid grid,
        string selector,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> burnDamageTargets,
        TimberbornQaSelectedCropTarget? selectedCropTarget)
    {
        TimberbornBurnDamageTargetState[] candidateStates = burnDamageTargets.Values
            .Where(TimberbornCropBurnTargetClassifier.IsCropOrHarvestable)
            .Where(state => selector != Selectors.Bush || state.TargetKind == TimberbornBurnDamageTargetKind.Resource)
            .Where(static state => state.RemainingCapacity > 0)
            .Where(static state => state.OwnedCellIndices.Count > 0)
            .OrderBy(static state => state.TargetKey.StableId, StringComparer.Ordinal)
            .ThenBy(static state => state.SpecId, StringComparer.Ordinal)
            .ToArray();

        TimberbornQaBurnDamageProbeTarget CropProbe(TimberbornBurnDamageTargetState state, int cell) =>
            Probe(state, imported.At(cell) ?? CreateSyntheticBurnDamageFieldTarget(grid, state, cell));

        // Retain stable owner order when several states claim the same cell.
        if (selectedCropTarget is { } selected)
        {
            int cell = grid.ToIndex(selected.X, selected.Y, selected.Z);
            var owner = candidateStates.FirstOrDefault(state => state.OwnedCellIndices.Contains(cell));
            if (owner is not null) return (CropProbe(owner, cell), selected.TargetSource);
        }

        int index = NearestCropCell(grid, candidateStates.SelectMany(state => state.OwnedCellIndices))
            ?? throw new InvalidOperationException("No crop or harvestable burn-damage target was found for QA crop stimulus.");
        var chosen = candidateStates.First(state => state.OwnedCellIndices.Contains(index));
        return (CropProbe(chosen, index), "registered_crop_target");
    }

    private static TimberbornQaBurnDamageProbeTarget Probe(
        TimberbornBurnDamageTargetState state, TimberbornImportedFieldTarget fieldTarget)
    {
        int spendUnits = BurnDamageProbeSpendUnits(state);
        byte probeFuel = (byte)Math.Clamp(Math.Max(state.FuelValue, spendUnits), 1, 15);
        byte spendFuel = (byte)Math.Max(0, probeFuel - spendUnits);
        byte probeFlammability = (byte)Math.Clamp((int)state.Flammability, 1, 3);

        return new TimberbornQaBurnDamageProbeTarget(
            state,
            fieldTarget,
            probeFuel,
            spendFuel,
            probeFlammability);
    }

    private static int BurnDamageProbeSpendUnits(TimberbornBurnDamageTargetState state)
    {
        int remainingCapacity = state.RemainingCapacity;
        if (remainingCapacity <= 0)
        {
            return 1;
        }

        int requestedSpend = state.TargetKind == TimberbornBurnDamageTargetKind.Structure
            ? Math.Max(
                QaStructureBurnDamageAcceptanceDamage,
                TimberbornStructureBurnDamageRollbackSink.MinimumUnfinishedDamage(state.DamageCapacity) - state.DamageTaken)
            : 1;

        return Math.Clamp(requestedSpend, 1, Math.Min(15, remainingCapacity));
    }

    private static TimberbornImportedFieldTarget CreateSyntheticBurnDamageFieldTarget(
        FireGrid grid,
        TimberbornBurnDamageTargetState state,
        int cellIndex)
    {
        (int x, int y, int z) = grid.FromIndex(cellIndex);
        byte probeFuel = (byte)Math.Clamp((int)state.FuelValue, 1, 15);
        byte probeFlammability = (byte)Math.Clamp((int)state.Flammability, 1, 3);
        ushort initialCell = PackedCell.Pack(
            fuel: probeFuel,
            heat: 0,
            flammability: probeFlammability,
            water: 0,
            terrain: 1,
            burningLevel: 0);

        return new TimberbornImportedFieldTarget(
            cellIndex,
            x,
            y,
            z,
            MaterialClassForBurnDamageKind(state.TargetKind),
            CompanionTargetId: 0,
            initialCell);
    }

    // All selectors arrive normalized. Infrastructure also accepts a zero-capacity
    // owner so the QA command can exercise its no-damage path.
    private static bool CanProbe(string selector, TimberbornBurnDamageTargetState state)
    {
        if (state.TargetKind == TimberbornBurnDamageTargetKind.Infrastructure)
        {
            string id = state.TargetKey.StableId;
            return selector switch
            {
                Selectors.Infrastructure => true,
                Selectors.PathInfrastructure => id.StartsWith("path_infrastructure:", StringComparison.Ordinal),
                Selectors.PowerInfrastructure => id.StartsWith("power_infrastructure:", StringComparison.Ordinal),
                Selectors.WaterInfrastructure => id.StartsWith("water_infrastructure:", StringComparison.Ordinal),
                _ => false,
            };
        }

        if (state.RemainingCapacity == 0) return false;
        if (state.TargetKind == TimberbornBurnDamageTargetKind.Storage) return selector == Selectors.Storage;
        if (state.TargetKind != TimberbornBurnDamageTargetKind.Structure) return false;

        return selector switch
        {
            Selectors.Storage => IsStorageStructure(state),
            Selectors.DistrictCenter => state.SpecId.Contains("DistrictCenter", StringComparison.OrdinalIgnoreCase),
            Selectors.Lodge => state.RemainingCapacity >= QaStructureBurnDamageAcceptanceDamage && IsLodge(state),
            Selectors.Building => state.RemainingCapacity >= QaStructureBurnDamageAcceptanceDamage && !IsStorageStructure(state),
            _ => false,
        };
    }

    private static bool IsStorageStructure(TimberbornBurnDamageTargetState state)
    {
        return state.TargetKey.StableId.StartsWith("stockpile:", StringComparison.Ordinal) ||
            state.SpecId.Contains("Warehouse", StringComparison.OrdinalIgnoreCase) ||
            state.SpecId.Contains("Pile", StringComparison.OrdinalIgnoreCase) ||
            state.SpecId.Contains("Tank", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLodge(TimberbornBurnDamageTargetState state) =>
        state.SpecId.Contains("Lodge", StringComparison.OrdinalIgnoreCase) ||
        state.TargetKey.StableId.Contains("lodge", StringComparison.OrdinalIgnoreCase);

    private static WildfireMaterialClass MaterialClassForBurnDamageKind(TimberbornBurnDamageTargetKind targetKind)
    {
        return targetKind switch
        {
            TimberbornBurnDamageTargetKind.Structure => WildfireMaterialClass.Building,
            TimberbornBurnDamageTargetKind.Storage => WildfireMaterialClass.Storage,
            TimberbornBurnDamageTargetKind.Infrastructure => WildfireMaterialClass.Infrastructure,
            TimberbornBurnDamageTargetKind.Tree => WildfireMaterialClass.Tree,
            TimberbornBurnDamageTargetKind.Crop => WildfireMaterialClass.Crop,
            _ => WildfireMaterialClass.Empty,
        };
    }

    internal sealed record CropExposureTarget(
        int CellIndex,
        string TargetSource,
        int RegisteredBurnDamageTargetCount,
        int RegisteredCropBurnTargetCount,
        int RegisteredCropBurnOwnedCellCount);
}
