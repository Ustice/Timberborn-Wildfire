using Wildfire.Core;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;
using static Wildfire.Timberborn.Qa.TimberbornQaTargetSelector;

namespace Wildfire.Timberborn.Qa;

/// <summary>Owns QA target selection, forced stimuli, and evidence accounting around simulator ticks.</summary>
public sealed class TimberbornQaController
{
    private FireSimChange? _pendingFuelSpend;
    private readonly QaBurnDurationTrial _duration;
    private readonly QaExposureCycles _exposure;
    private readonly ITimberbornQaWorld _world;
    private readonly TimberbornQaTargetSelector _targets;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly TimberbornSustainedIgnitionScheduler _ignition;

    internal TimberbornQaController(ITimberbornQaWorld world, TimberbornSustainedIgnitionScheduler ignition, ITimberbornFireLogSink logSink)
    {
        _world = world;
        _duration = new(logSink);
        _exposure = new(world, logSink);
        _targets = new TimberbornQaTargetSelector(() => world.ImportedTargets, logSink);
        _ignition = ignition;
        _logSink = logSink;
    }

    public TimberbornQaBurnDurationProofState BurnDurationProofState => _duration.State;
    public TimberbornQaDeltaStimulusSustainedHeatState? QaDeltaStimulusSustainedHeatState => _exposure.State;

    internal void Reset()
    {
        _pendingFuelSpend = null;
        _exposure.Reset();
        _duration.Reset();
    }

    // A probe needs two distinct steps. Never combine its fuel decrease
    // with the initial change or with an unrelated queued input.
    internal void PrepareTick()
    {
        if (_pendingFuelSpend is not { } change || _world.RegisteredChangeCountSinceLastDispatch > 0) return;
        _world.RegisterChange(change, "qa_burn_damage_spend", shouldLog: false);
        _world.LogRegisteredChanges("qa_burn_damage_spend", 1);
        _pendingFuelSpend = null;
    }

    internal void CompleteTickPreparation(string? sustainedInputSource)
    {
        _duration.PrepareTick(sustainedInputSource);
        _exposure.PrepareTick();
    }

    internal void AfterTick(GpuFireStepResult result)
    {
        _exposure.AfterTick(result.Tick);
        _duration.AfterTick(result);
    }

    public TimberbornQaDeltaStimulusResult QueueQaDeltaStimulus(
        string targetSelector = TimberbornQaFieldTargetSelectors.Default,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>? burnDamageTargets = null,
        ITimberbornExplosiveInfrastructureTargetApi? explosiveInfrastructureTargetApi = null,
        ITimberbornDetonatorFireSafetyTargetApi? detonatorFireSafetyTargetApi = null,
        ITimberbornTunnelFireTargetApi? tunnelFireTargetApi = null,
        TimberbornQaSelectedCropTarget? selectedCropTarget = null,
        TimberbornBeaverFieldExposureQaTarget? beaverExposureTarget = null)
    {
        FireGrid grid = _world.RequireInitializedGrid();
        string normalizedSelector = TimberbornQaFieldTargetSelectors.Normalize(targetSelector);
        if (normalizedSelector is TimberbornQaFieldTargetSelectors.BeaverExposure or
            TimberbornQaFieldTargetSelectors.ToxicBeaverExposure)
        {
            return RegisterSustainedBeaverExposureDeltaStimulus(grid, normalizedSelector, beaverExposureTarget);
        }

        if (normalizedSelector is TimberbornQaFieldTargetSelectors.Crop or TimberbornQaFieldTargetSelectors.Bush &&
            burnDamageTargets is not null)
        {
            TimberbornQaBurnDamageProbeTarget target = _targets.FindCropBurnDamageProbeTarget(
                grid,
                normalizedSelector,
                burnDamageTargets,
                selectedCropTarget);
            int queuedChangeCount = RegisterBurnDamageProbe(target, "qa_crop_burn_damage_stimulus");
            TimberbornCropBurnTargetRegistrationSummary cropSummary =
                TimberbornCropBurnTargetClassifier.SummarizeRegisteredTargets(burnDamageTargets.Values);

            return new TimberbornQaDeltaStimulusResult(
                normalizedSelector,
                target.FieldTarget.CellIndex,
                target.FieldTarget.X,
                target.FieldTarget.Y,
                target.FieldTarget.Z,
                target.FieldTarget.MaterialClass,
                target.FieldTarget.CompanionTargetId,
                target.FieldTarget.InitialCell,
                QaIgnitionHeat,
                QueuedHeatChangeCount: queuedChangeCount,
                BurnDamageTargetKey: target.State.TargetKey.StableId,
                BurnDamageSpecId: target.State.SpecId,
                BurnDamageTargetKind: target.State.TargetKind,
                BurnDamageRemainingCapacity: target.State.RemainingCapacity,
                BurnDamageProbeFuel: target.ProbeFuel,
                BurnDamageSpendFuel: target.SpendFuel,
                TargetSource: selectedCropTarget?.TargetSource ?? "registered_crop_target",
                RegisteredBurnDamageTargetCount: burnDamageTargets.Count,
                RegisteredCropBurnTargetCount: cropSummary.TargetCount,
                RegisteredCropBurnOwnedCellCount: cropSummary.OwnedCellCount);
        }

        if (normalizedSelector is TimberbornQaFieldTargetSelectors.Default or TimberbornQaFieldTargetSelectors.Crop)
        {
            TimberbornQaDeltaStimulusTargetSelection? cropTarget =
                FindCropDeltaStimulusTarget(grid, burnDamageTargets, selectedCropTarget);
            if (cropTarget is not null)
            {
                return RegisterSustainedCropDeltaStimulus(normalizedSelector, cropTarget);
            }
        }

        if (TimberbornQaFieldTargetSelectors.IsDirectConsequenceTargetSelector(normalizedSelector))
        {
            TimberbornQaDirectConsequenceTarget target = _targets.FindDirectConsequenceTarget(
                grid,
                normalizedSelector,
                explosiveInfrastructureTargetApi,
                detonatorFireSafetyTargetApi,
                tunnelFireTargetApi);
            int queuedChangeCount = RegisterDirectConsequenceTargetProbe(target, "qa_direct_consequence_target_stimulus");

            return new TimberbornQaDeltaStimulusResult(
                normalizedSelector,
                target.CellIndex,
                target.X,
                target.Y,
                target.Z,
                WildfireMaterialClass.Infrastructure,
                CompanionTargetId: 0,
                target.InitialCell,
                QaIgnitionHeat,
                QueuedHeatChangeCount: queuedChangeCount,
                DirectTargetKind: target.Kind,
                DirectTargetStableId: target.StableId,
                DirectTargetScannedCellCount: target.ScannedCellCount);
        }

        if (TimberbornQaFieldTargetSelectors.IsBurnDamageProbeSelector(normalizedSelector))
        {
            TimberbornQaBurnDamageProbeTarget target = _targets.FindBurnDamageProbeTarget(
                grid,
                normalizedSelector,
                burnDamageTargets);
            int queuedChangeCount = RegisterBurnDamageProbe(target, "qa_burn_damage_stimulus");

            return new TimberbornQaDeltaStimulusResult(
                normalizedSelector,
                target.FieldTarget.CellIndex,
                target.FieldTarget.X,
                target.FieldTarget.Y,
                target.FieldTarget.Z,
                target.FieldTarget.MaterialClass,
                target.FieldTarget.CompanionTargetId,
                target.FieldTarget.InitialCell,
                QaIgnitionHeat,
                QueuedHeatChangeCount: queuedChangeCount,
                BurnDamageTargetKey: target.State.TargetKey.StableId,
                BurnDamageSpecId: target.State.SpecId,
                BurnDamageTargetKind: target.State.TargetKind,
                BurnDamageRemainingCapacity: target.State.RemainingCapacity,
                BurnDamageProbeFuel: target.ProbeFuel,
                BurnDamageSpendFuel: target.SpendFuel);
        }

        if (normalizedSelector == TimberbornQaFieldTargetSelectors.TaintedAsh)
        {
            return QueueTaintedAshDeltaStimulus(normalizedSelector);
        }

        TimberbornImportedFieldTarget ignitionTarget = normalizedSelector switch
        {
            TimberbornQaFieldTargetSelectors.CenterTree => _targets.FindImportedTarget(
                candidate => IsBurnableImportedTarget(candidate) &&
                    candidate.MaterialClass == WildfireMaterialClass.Tree,
                OrderByCenterDistance(grid),
                $"No imported center tree field target was found for QA delta stimulus selector '{normalizedSelector}'."),
            TimberbornQaFieldTargetSelectors.ContaminatedTree => _targets.FindImportedTarget(
                candidate => IsBurnableImportedTarget(candidate) &&
                    candidate.MaterialClass == WildfireMaterialClass.Tree &&
                    candidate.SoilContamination > 0,
                OrderByDescendingSoilContamination(),
                $"No imported contaminated tree field target was found for QA delta stimulus selector '{normalizedSelector}'."),
            _ => _targets.FindImportedTarget(
                candidate => IsBurnableImportedTarget(candidate) &&
                    TimberbornQaFieldTargetSelectors.Matches(candidate.MaterialClass, normalizedSelector),
                $"No imported burnable field target was found for QA delta stimulus selector '{normalizedSelector}'."),
        };
        int queuedHeatChangeCount = RegisterIgnitionCluster(grid, ignitionTarget.CellIndex, "qa_delta_stimulus",
            forceBurn: normalizedSelector == TimberbornQaFieldTargetSelectors.ContaminatedTree);

        return new TimberbornQaDeltaStimulusResult(
            normalizedSelector,
            ignitionTarget.CellIndex,
            ignitionTarget.X,
            ignitionTarget.Y,
            ignitionTarget.Z,
            ignitionTarget.MaterialClass,
            ignitionTarget.CompanionTargetId,
            ignitionTarget.InitialCell,
            QaIgnitionHeat,
            QueuedHeatChangeCount: queuedHeatChangeCount);
    }

    private TimberbornQaDeltaStimulusResult QueueTaintedAshDeltaStimulus(string normalizedSelector)
    {
        TimberbornImportedFieldTarget target = _targets.FindImportedTarget(
            candidate => IsBurnableImportedTarget(candidate) &&
                TimberbornQaFieldTargetSelectors.Matches(candidate.MaterialClass, normalizedSelector),
            OrderByDescendingSoilContamination(),
            $"No imported burnable field target was found for QA tainted ash selector '{normalizedSelector}'.");
        _world.RegisterChange(
            new FireSimChange(
                CellIndex: target.CellIndex,
                SetAsh: QaTaintedAshAmount,
                SetAshContamination: QaTaintedAshContamination),
            "qa_tainted_ash_stimulus");

        return new TimberbornQaDeltaStimulusResult(
            normalizedSelector,
            target.CellIndex,
            target.X,
            target.Y,
            target.Z,
            target.MaterialClass,
            target.CompanionTargetId,
            target.InitialCell,
            SetHeat: 0,
            QueuedHeatChangeCount: 0,
            SetAsh: QaTaintedAshAmount,
            SetAshContamination: QaTaintedAshContamination,
            QueuedAshChangeCount: 1,
            TargetSource: "qa_tainted_ash_field");
    }

    public TimberbornQaDeltaStimulusResult QueueQaSelectedTreeDeltaStimulus(
        ITimberbornQaSelectedTreeTargetProvider targetProvider)
    {
        if (targetProvider is null)
        {
            throw new ArgumentNullException(nameof(targetProvider));
        }

        TimberbornImportedFieldTarget target =
            targetProvider.FindSelectedTreeTarget(_world.RequireInitializedGrid(), _world.ImportedTargets);
        if (!IsBurnableImportedTarget(target) || target.MaterialClass != WildfireMaterialClass.Tree)
        {
            throw new InvalidOperationException(
                "The selected Timberborn entity did not resolve to a burnable imported tree field target.");
        }

        int queuedHeatChangeCount = RegisterIgnitionCluster(_world.RequireInitializedGrid(), target.CellIndex, "qa_selected_tree_delta_stimulus");

        return new TimberbornQaDeltaStimulusResult(
            TimberbornQaFieldTargetSelectors.SelectedTree,
            target.CellIndex,
            target.X,
            target.Y,
            target.Z,
            target.MaterialClass,
            target.CompanionTargetId,
            target.InitialCell,
            QaIgnitionHeat,
            QueuedHeatChangeCount: queuedHeatChangeCount);
    }

    public TimberbornQaBuildingBurnoutStimulusResult QueueBuildingBurnoutQaStimulus(
        ITimberbornQaBuildingBurnoutStimulusTargetProvider targetProvider)
    {
        if (targetProvider is null)
        {
            throw new ArgumentNullException(nameof(targetProvider));
        }

        TimberbornQaBuildingBurnoutStimulusTarget target = targetProvider.FindTarget(_world.RequireInitializedGrid());
        _world.RegisterChange(new FireSimChange(CellIndex: target.CellIndex, SetHeat: QaIgnitionHeat), "qa_building_burnout_heat");
        _world.RegisterChange(new FireSimChange(CellIndex: target.CellIndex, SetFuel: QaSpentFuel), "qa_building_burnout_stimulus");

        return new TimberbornQaBuildingBurnoutStimulusResult(
            target.CellIndex,
            target.X,
            target.Y,
            target.Z,
            target.ScannedCellCount,
            QaIgnitionHeat,
            QaSpentFuel,
            QueuedFieldChangeCount: 2);
    }

    public TimberbornQaWaterSuppressionStimulusResult QueueWaterSuppressionQaStimulus(
        string targetSelector = TimberbornQaFieldTargetSelectors.Default)
    {
        _ = _world.RequireInitializedGrid();
        string normalizedSelector = TimberbornQaFieldTargetSelectors.Normalize(targetSelector);
        TimberbornImportedFieldTarget target = _targets.FindImportedTarget(
            candidate => IsWaterSuppressionTarget(candidate, normalizedSelector) &&
                PackedCell.Water(candidate.InitialCell) < QaWaterSuppressionWater,
            $"No imported burnable field target without maximum water was found for QA water suppression selector '{normalizedSelector}'.");
        _world.RegisterChange(
            new FireSimChange(CellIndex: target.CellIndex, SetWater: QaWaterSuppressionWater),
            "qa_water_suppression");

        return new TimberbornQaWaterSuppressionStimulusResult(
            normalizedSelector,
            target.CellIndex,
            target.X,
            target.Y,
            target.Z,
            target.MaterialClass,
            target.CompanionTargetId,
            target.InitialCell,
            QaWaterSuppressionWater,
            QueuedWaterChangeCount: 1,
            TargetSoilContamination: target.SoilContamination,
            IsAffectedCellContaminated: target.SoilContamination > 0,
            IsContaminatedSuppressionInput: target.MaterialClass == WildfireMaterialClass.Badwater,
            IsBadwaterSuppressionInput: target.MaterialClass == WildfireMaterialClass.Badwater);
    }

    public TimberbornQaAshWaterStimulusResult QueueAshWaterQaStimulus(string target)
    {
        _ = _world.RequireInitializedGrid();
        string normalizedTarget = TimberbornQaAshWaterStimulusTargets.Normalize(target);
        TimberbornImportedFieldTarget selectedTarget = _targets.FindImportedTarget(
            candidate => IsBurnableImportedTarget(candidate) &&
                PackedCell.Water(candidate.InitialCell) < QaWaterSuppressionWater,
            normalizedTarget == TimberbornQaAshWaterStimulusTargets.Tainted
                ? OrderByDescendingSoilContamination()
                : static targets => targets.OrderBy(static target => target.CellIndex),
            $"No imported burnable field target without maximum water was found for QA ash-water target '{normalizedTarget}'.");
        byte ashContamination = normalizedTarget == TimberbornQaAshWaterStimulusTargets.Tainted
            ? QaTaintedAshContamination
            : (byte)0;

        _world.RegisterChange(
            new FireSimChange(
                CellIndex: selectedTarget.CellIndex,
                SetAsh: QaTaintedAshAmount,
                SetAshContamination: ashContamination,
                SetWater: QaWaterSuppressionWater),
            "qa_ash_water_stimulus");

        return new TimberbornQaAshWaterStimulusResult(
            normalizedTarget,
            normalizedTarget,
            selectedTarget.CellIndex,
            selectedTarget.X,
            selectedTarget.Y,
            selectedTarget.Z,
            selectedTarget.MaterialClass,
            selectedTarget.CompanionTargetId,
            selectedTarget.InitialCell,
            QaTaintedAshAmount,
            ashContamination,
            QaWaterSuppressionWater,
            QueuedAshChangeCount: 1,
            QueuedWaterChangeCount: 1,
            ExpectedWaterTaintAttemptCount: normalizedTarget == TimberbornQaAshWaterStimulusTargets.Tainted ? 1 : 0,
            ExpectedWaterTaint: normalizedTarget == TimberbornQaAshWaterStimulusTargets.Tainted);
    }

    public TimberbornQaBurnDurationStimulusResult QueueBurnDurationQaStimulus(string target)
    {
        FireGrid grid = _world.RequireInitializedGrid();
        TimberbornQaBurnDurationStimulusTarget selectedTarget =
            TimberbornQaBurnDurationStimulusTargets.SelectTarget(grid, _world.ImportedTargets, target);
        return _duration.Start(selectedTarget, _world, _ignition);
    }

    private TimberbornQaDeltaStimulusResult RegisterSustainedCropDeltaStimulus(
        string normalizedSelector,
        TimberbornQaDeltaStimulusTargetSelection target)
    {
        int cellIndex = _world.RequireInitializedGrid().ToIndex(target.Coordinates.X, target.Coordinates.Y, target.Coordinates.Z);
        var cycle = _exposure.Start(new(
            cellIndex,
            target.Coordinates.X,
            target.Coordinates.Y,
            target.Coordinates.Z,
            QaDeltaStimulusCell,
            target.TargetSource,
            QaDeltaStimulusSustainedHeatCycleCount));

        return new TimberbornQaDeltaStimulusResult(
            normalizedSelector,
            cellIndex,
            target.Coordinates.X,
            target.Coordinates.Y,
            target.Coordinates.Z,
            WildfireMaterialClass.Crop,
            CompanionTargetId: 0,
            QaDeltaStimulusCell,
            QaIgnitionHeat,
            QueuedHeatChangeCount: cycle.QueuedCycleNumber.HasValue ? 1 : 0,
            TargetSource: target.TargetSource,
            RegisteredBurnDamageTargetCount: target.RegisteredBurnDamageTargetCount,
            RegisteredCropBurnTargetCount: target.RegisteredCropBurnTargetCount,
            RegisteredCropBurnOwnedCellCount: target.RegisteredCropBurnOwnedCellCount,
            SustainedHeatSetCell: QaDeltaStimulusCell,
            SustainedHeatRequestedCycleCount: QaDeltaStimulusSustainedHeatCycleCount,
            SustainedHeatCompletedCycleCount: cycle.CompletedCycleCount,
            SustainedHeatRemainingCycleCount: cycle.RemainingCycleCount,
            SustainedHeatQueuedCycleNumber: cycle.QueuedCycleNumber);
    }

    private TimberbornQaDeltaStimulusResult RegisterSustainedBeaverExposureDeltaStimulus(
        FireGrid grid,
        string normalizedSelector,
        TimberbornBeaverFieldExposureQaTarget? target)
    {
        if (target is not { Beaver: { } beaver, CellIndex: int cellIndex })
        {
            string reason = target?.UnavailableReason ?? "beaver_position_unavailable";
            throw new InvalidOperationException(
                $"QA beaver-exposure stimulus requires available beaver position sampling: {reason}.");
        }

        var (x, y, z) = grid.FromIndex(cellIndex);
        TimberbornImportedFieldTarget? importedTarget = _world.ImportedTargets
            .Where(imported => imported.CellIndex == cellIndex)
            .Select(imported => (TimberbornImportedFieldTarget?)imported)
            .FirstOrDefault();
        bool queueToxicSmoke = normalizedSelector == TimberbornQaFieldTargetSelectors.ToxicBeaverExposure;
        var cycle = _exposure.Start(new(
            cellIndex,
            x,
            y,
            z,
            QaBeaverSmokeExposureStimulusCell,
            queueToxicSmoke ? "beaver_candidate_toxic_smoke_cell" : "beaver_candidate_cell",
            QaDeltaStimulusSustainedHeatCycleCount,
            QueueFullFieldState: true,
            CellIndices: target.CellIndices,
            SetSmoke: queueToxicSmoke ? QaBeaverToxicSmokeExposureSmoke : null,
            SetSmokeContamination: queueToxicSmoke ? QaBeaverToxicSmokeExposureContamination : null));
        int queuedCellCount = cycle.QueuedCycleNumber.HasValue
            ? target.CellIndices.Count
            : 0;

        return new TimberbornQaDeltaStimulusResult(
            normalizedSelector,
            cellIndex,
            x,
            y,
            z,
            importedTarget?.MaterialClass ?? WildfireMaterialClass.Unknown,
            importedTarget?.CompanionTargetId ?? 0,
            importedTarget?.InitialCell ?? 0,
            QaIgnitionHeat,
            QueuedHeatChangeCount: queuedCellCount,
            TargetSource: cycle.TargetSource,
            SustainedHeatSetCell: QaBeaverSmokeExposureStimulusCell,
            SustainedHeatRequestedCycleCount: QaDeltaStimulusSustainedHeatCycleCount,
            SustainedHeatCompletedCycleCount: cycle.CompletedCycleCount,
            SustainedHeatRemainingCycleCount: cycle.RemainingCycleCount,
            SustainedHeatQueuedCycleNumber: cycle.QueuedCycleNumber,
            BeaverExposureTargetBeaverId: beaver.BeaverId,
            BeaverExposureTargetBeaverX: beaver.X,
            BeaverExposureTargetBeaverY: beaver.Y,
            BeaverExposureTargetBeaverZ: beaver.Z,
            BeaverExposureTargetCandidateCells: target.CellIndices.Count,
            BeaverExposureTargetSampledBeavers: target.SampledBeaverCount,
            BeaverExposureTargetSkippedNoPositionApi: target.SkippedNoPositionApiCount,
            BeaverExposureTargetSkippedBoundedSampling: 0,
            SetSmoke: queueToxicSmoke ? QaBeaverToxicSmokeExposureSmoke : null,
            SetSmokeContamination: queueToxicSmoke ? QaBeaverToxicSmokeExposureContamination : null,
            QueuedSmokeChangeCount: queueToxicSmoke ? queuedCellCount : null);
    }

    private int RegisterIgnitionCluster(FireGrid grid, int centerCellIndex, string source, bool forceBurn = false)
    {
        var (x, y, z) = grid.FromIndex(centerCellIndex);
        int radius = forceBurn ? 1 : 2;
        var changes = _world.ImportedTargets
            .Where(IsBurnableImportedTarget)
            .Where(cell => Math.Abs(cell.X - x) <= radius && Math.Abs(cell.Y - y) <= radius && Math.Abs(cell.Z - z) <= 1)
            .OrderBy(cell => Math.Abs(cell.X - x) + Math.Abs(cell.Y - y) + Math.Abs(cell.Z - z))
            .ThenBy(cell => cell.CellIndex)
            .Take(forceBurn ? 9 : 25)
            .Select(cell => forceBurn
                ? new FireSimChange(CellIndex: cell.CellIndex, SetFuel: QaIgnitionFuel, SetHeat: QaIgnitionHeat,
                    SetFlammability: QaIgnitionFlammability, SetWater: QaIgnitionWater, SetBurningLevel: 7)
                : new FireSimChange(CellIndex: cell.CellIndex, SetHeat: QaIgnitionHeat))
            .ToArray();

        if (changes.Length == 0)
            throw new InvalidOperationException(forceBurn
                ? "No imported burnable field targets were found for the QA forced ignition cluster."
                : "No imported burnable field targets were found for the QA ignition cluster.");

        foreach (var change in changes) _world.RegisterChange(change, source, shouldLog: false);
        _ignition.Start(changes, source);
        _world.LogRegisteredChanges(source, changes.Length);
        return changes.Length;
    }

    private int RegisterBurnDamageProbe(TimberbornQaBurnDamageProbeTarget target, string source)
    {
        FireSimChange primeChange = new(
            CellIndex: target.FieldTarget.CellIndex,
            SetFuel: target.ProbeFuel,
            SetHeat: QaIgnitionHeat,
            SetFlammability: target.ProbeFlammability);
        ScheduleFuelSpend(source, primeChange, target.SpendFuel);
        _logSink.Info(
            "wildfire_timberborn_qa_burn_damage_spend_scheduled " +
            $"source={source} " +
            $"cell_index={target.FieldTarget.CellIndex} " +
            $"target_material={target.FieldTarget.MaterialClass} " +
            $"burn_damage_target_key={TimberbornLog.FormatToken(target.State.TargetKey.StableId)} " +
            $"burn_damage_spec_id={TimberbornLog.FormatToken(target.State.SpecId)} " +
            $"burn_damage_target_kind={target.State.TargetKind} " +
            $"remaining_capacity={target.State.RemainingCapacity} " +
            $"probe_fuel={target.ProbeFuel} " +
            $"spend_fuel={target.SpendFuel} " +
            "scheduled_changes=1");

        return 2;
    }

    private int RegisterDirectConsequenceTargetProbe(TimberbornQaDirectConsequenceTarget target, string source)
    {
        FireSimChange primeChange = new(
            CellIndex: target.CellIndex,
            SetFuel: QaIgnitionFuel,
            SetHeat: QaIgnitionHeat,
            SetFlammability: QaIgnitionFlammability);
        ScheduleFuelSpend(source, primeChange, (byte)Math.Max(0, QaIgnitionFuel - 1));
        _logSink.Info(
            "wildfire_timberborn_qa_direct_consequence_target_stimulus_scheduled " +
            $"source={source} " +
            $"cell_index={target.CellIndex} " +
            $"target_kind={TimberbornLog.FormatToken(target.Kind)} " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"scanned_cells={target.ScannedCellCount} " +
            "scheduled_changes=1");

        return 2;
    }

    private void ScheduleFuelSpend(string source, FireSimChange initial, byte remainingFuel)
    {
        _world.RegisterChange(initial, source, shouldLog: false);
        _pendingFuelSpend = initial with { SetFuel = remainingFuel };
        _world.LogRegisteredChanges(source, 1);
    }
}
