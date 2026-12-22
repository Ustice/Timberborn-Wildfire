using Wildfire.Core;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;

namespace Wildfire.Timberborn.Qa;

/// <summary>Resolves imported and live consequence targets without registering simulator inputs.</summary>
internal sealed class TimberbornQaTargetSelector
{
    private readonly Func<IReadOnlyList<TimberbornImportedFieldTarget>> _readTargets;
    private readonly ITimberbornFireLogSink _logSink;
    private IReadOnlyList<TimberbornImportedFieldTarget> ImportedTargets => _readTargets();

    internal TimberbornQaTargetSelector(Func<IReadOnlyList<TimberbornImportedFieldTarget>> readTargets, ITimberbornFireLogSink logSink)
    {
        _readTargets = readTargets;
        _logSink = logSink;
    }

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

    internal TimberbornImportedFieldTarget FindIgnitionTarget(FireGrid grid, string selector)
    {
        return selector switch
        {
            Selectors.CenterTree => FindImportedTarget(
                candidate => IsBurnableImportedTarget(candidate) &&
                    candidate.MaterialClass == WildfireMaterialClass.Tree,
                OrderByCenterDistance(grid),
                $"No imported center tree field target was found for QA delta stimulus selector '{selector}'."),
            Selectors.ContaminatedTree => FindImportedTarget(
                candidate => IsBurnableImportedTarget(candidate) &&
                    candidate.MaterialClass == WildfireMaterialClass.Tree &&
                    candidate.SoilContamination > 0,
                OrderByDescendingSoilContamination(),
                $"No imported contaminated tree field target was found for QA delta stimulus selector '{selector}'."),
            _ => FindImportedTarget(
                candidate => IsBurnableImportedTarget(candidate) &&
                    Selectors.Matches(candidate.MaterialClass, selector),
                $"No imported burnable field target was found for QA delta stimulus selector '{selector}'."),
        };
    }

    internal TimberbornImportedFieldTarget FindTaintedAshTarget(string selector)
    {
        return FindImportedTarget(
            candidate => IsBurnableImportedTarget(candidate) &&
                Selectors.Matches(candidate.MaterialClass, selector),
            OrderByDescendingSoilContamination(),
            $"No imported burnable field target was found for QA tainted ash selector '{selector}'.");
    }

    internal TimberbornImportedFieldTarget FindWaterSuppressionTarget(string selector)
    {
        return FindImportedTarget(
            candidate => IsWaterSuppressionTarget(candidate, selector) &&
                PackedCell.Water(candidate.InitialCell) < QaWaterSuppressionWater,
            $"No imported burnable field target without maximum water was found for QA water suppression selector '{selector}'.");
    }

    internal TimberbornImportedFieldTarget FindAshWaterTarget(string normalizedTarget)
    {
        return FindImportedTarget(
            candidate => IsBurnableImportedTarget(candidate) &&
                PackedCell.Water(candidate.InitialCell) < QaWaterSuppressionWater,
            normalizedTarget == TimberbornQaAshWaterStimulusTargets.Tainted
                ? OrderByDescendingSoilContamination()
                : static targets => targets.OrderBy(static target => target.CellIndex),
            $"No imported burnable field target without maximum water was found for QA ash-water target '{normalizedTarget}'.");
    }

    private TimberbornImportedFieldTarget FindImportedTarget(
        Func<TimberbornImportedFieldTarget, bool> predicate,
        string notFoundMessage)
    {
        return FindImportedTarget(
            predicate,
            static targets => targets.OrderBy(static target => target.CellIndex),
            notFoundMessage);
    }

    private TimberbornImportedFieldTarget FindImportedTarget(
        Func<TimberbornImportedFieldTarget, bool> predicate,
        Func<IEnumerable<TimberbornImportedFieldTarget>, IOrderedEnumerable<TimberbornImportedFieldTarget>> order,
        string notFoundMessage)
    {
        IEnumerable<TimberbornImportedFieldTarget> candidates = ImportedTargets.Where(predicate);
        return order(candidates)
            .Select(static target => (TimberbornImportedFieldTarget?)target)
            .FirstOrDefault() ?? throw new InvalidOperationException(notFoundMessage);
    }

    internal TimberbornQaDirectConsequenceTarget FindDirectConsequenceTarget(
        FireGrid grid,
        string selector,
        ITimberbornExplosiveInfrastructureTargetApi? explosives,
        ITimberbornDetonatorFireSafetyTargetApi? detonators,
        ITimberbornTunnelFireTargetApi? tunnels)
    {
        Func<int, string?> lookup = selector switch
        {
            Selectors.Dynamite when explosives != null => i =>
                explosives.ResolveTarget(new(i, Tick: 0, Heat: QaIgnitionHeat, IsBurning: true))?.StableId,
            Selectors.Detonator when detonators != null => i =>
                PlacedId(detonators.ResolveTarget(new(i, Tick: 0, Heat: QaIgnitionHeat, IsBurning: true))?.StableId,
                    TimberbornDetonatorFireSafetyStableIds.UnavailablePrefix),
            Selectors.Tunnel when tunnels != null => i =>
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
                _logSink.Warning(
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

    internal TimberbornQaBurnDamageProbeTarget FindBurnDamageProbeTarget(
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
                if (selector == Selectors.Lodge && !ImportedTargets.Any(target => target.CellIndex == cell)) continue;
                return CreateBurnDamageProbeTarget(grid, state, cell);
            }
        }

        throw new InvalidOperationException(
            $"No TWF-075 burn-damage owned target was found for QA selector '{selector}'.");
    }

    internal TimberbornQaBurnDamageProbeTarget FindCropBurnDamageProbeTarget(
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

        // Retain stable owner order when several states claim the same cell.
        if (selectedCropTarget is { } selected)
        {
            int cell = grid.ToIndex(selected.X, selected.Y, selected.Z);
            var owner = candidateStates.FirstOrDefault(state => state.OwnedCellIndices.Contains(cell));
            if (owner is not null) return CreateBurnDamageProbeTarget(grid, owner, cell);
        }

        int index = NearestCropCell(grid, candidateStates.SelectMany(state => state.OwnedCellIndices))
            ?? throw new InvalidOperationException("No crop or harvestable burn-damage target was found for QA crop stimulus.");
        var chosen = candidateStates.First(state => state.OwnedCellIndices.Contains(index));
        return CreateBurnDamageProbeTarget(grid, chosen, index);
    }

    private TimberbornQaBurnDamageProbeTarget CreateBurnDamageProbeTarget(
        FireGrid grid,
        TimberbornBurnDamageTargetState state,
        int cellIndex)
    {
        TimberbornImportedFieldTarget fieldTarget = ImportedTargets
            .Where(target => target.CellIndex == cellIndex)
            .Select(static target => (TimberbornImportedFieldTarget?)target)
            .FirstOrDefault() ??
            CreateSyntheticBurnDamageFieldTarget(grid, state, cellIndex);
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

    private static Func<IEnumerable<TimberbornImportedFieldTarget>, IOrderedEnumerable<TimberbornImportedFieldTarget>> OrderByCenterDistance(
        FireGrid grid)
    {
        float centerX = (grid.Width - 1) / 2f;
        float centerY = (grid.Height - 1) / 2f;
        float centerZ = (grid.Depth - 1) / 2f;
        return targets => targets
            .OrderBy(target => SquaredDistance(target, centerX, centerY, centerZ))
            .ThenBy(static target => target.CellIndex);
    }

    private static float SquaredDistance(TimberbornImportedFieldTarget target, float centerX, float centerY, float centerZ)
    {
        float dx = target.X - centerX;
        float dy = target.Y - centerY;
        float dz = target.Z - centerZ;
        return dx * dx + dy * dy + dz * dz;
    }

    private static Func<IEnumerable<TimberbornImportedFieldTarget>, IOrderedEnumerable<TimberbornImportedFieldTarget>>
        OrderByDescendingSoilContamination()
    {
        return targets => targets
            .OrderByDescending(static target => target.SoilContamination)
            .ThenByDescending(static target => PackedCell.Fuel(target.InitialCell))
            .ThenBy(static target => target.CellIndex);
    }

    internal static bool IsBurnableImportedTarget(TimberbornImportedFieldTarget target)
    {
        return PackedCell.Terrain(target.InitialCell) == 1 &&
            PackedCell.Fuel(target.InitialCell) > 0 &&
            PackedCell.Flammability(target.InitialCell) > 0 &&
            target.MaterialClass is WildfireMaterialClass.Tree or
                WildfireMaterialClass.Vegetation or
                WildfireMaterialClass.Crop or
                WildfireMaterialClass.Building or
                WildfireMaterialClass.Storage;
    }

    private static bool IsWaterSuppressionTarget(TimberbornImportedFieldTarget target, string normalizedSelector)
    {
        if (!IsBurnableImportedTarget(target) ||
            !Selectors.Matches(target.MaterialClass, normalizedSelector))
        {
            return false;
        }

        return normalizedSelector != Selectors.ContaminatedTree ||
            target.SoilContamination > 0;
    }

    internal sealed record CropExposureTarget(
        int CellIndex,
        string TargetSource,
        int RegisteredBurnDamageTargetCount,
        int RegisteredCropBurnTargetCount,
        int RegisteredCropBurnOwnedCellCount);
}
