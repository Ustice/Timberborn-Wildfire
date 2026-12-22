using Wildfire.Core;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;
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
        string targetSelector = Selectors.Default,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>? burnDamageTargets = null,
        ITimberbornExplosiveInfrastructureTargetApi? explosiveInfrastructureTargetApi = null,
        ITimberbornDetonatorFireSafetyTargetApi? detonatorFireSafetyTargetApi = null,
        ITimberbornTunnelFireTargetApi? tunnelFireTargetApi = null,
        TimberbornQaSelectedCropTarget? selectedCropTarget = null,
        TimberbornBeaverFieldExposureQaTarget? beaverExposureTarget = null)
    {
        FireGrid grid = _world.RequireInitializedGrid();
        string selector = Selectors.Normalize(targetSelector);
        if (selector is Selectors.BeaverExposure or Selectors.ToxicBeaverExposure)
            return RegisterSustainedBeaverExposureDeltaStimulus(grid, selector, beaverExposureTarget);

        // Explicit crop and bush probes spend fuel on a registered owner.
        // The default instead holds heat on a cell, even without an owner.
        if (selector is Selectors.Crop or Selectors.Bush && burnDamageTargets is not null)
        {
            var crop = _targets.FindCropBurnDamageProbeTarget(grid, selector, burnDamageTargets, selectedCropTarget);
            var receipt = RegisterBurnDamageProbe(selector, crop, "qa_crop_burn_damage_stimulus");
            var summary = TimberbornCropBurnTargetClassifier.SummarizeRegisteredTargets(burnDamageTargets.Values);
            return receipt with
            {
                TargetSource = selectedCropTarget?.TargetSource ?? "registered_crop_target",
                RegisteredBurnDamageTargetCount = burnDamageTargets.Count,
                RegisteredCropBurnTargetCount = summary.TargetCount,
                RegisteredCropBurnOwnedCellCount = summary.OwnedCellCount,
            };
        }

        if (selector is Selectors.Default or Selectors.Crop &&
            FindCropDeltaStimulusTarget(grid, burnDamageTargets, selectedCropTarget) is { } exposure)
            return RegisterSustainedCropDeltaStimulus(grid, selector, exposure);

        if (Selectors.IsDirectConsequenceTargetSelector(selector))
        {
            var placed = _targets.FindDirectConsequenceTarget(grid, selector,
                explosiveInfrastructureTargetApi, detonatorFireSafetyTargetApi, tunnelFireTargetApi);
            return RegisterDirectConsequenceTargetProbe(placed);
        }

        if (Selectors.IsBurnDamageProbeSelector(selector))
        {
            var owner = _targets.FindBurnDamageProbeTarget(grid, selector, burnDamageTargets);
            return RegisterBurnDamageProbe(selector, owner, "qa_burn_damage_stimulus");
        }

        if (selector == Selectors.TaintedAsh) return QueueTaintedAshDeltaStimulus(selector);

        var ignitionTarget = _targets.FindIgnitionTarget(grid, selector);
        return RegisterIgnitionCluster(grid, selector, ignitionTarget, "qa_delta_stimulus");
    }

    private TimberbornQaDeltaStimulusResult QueueTaintedAshDeltaStimulus(string selector)
    {
        var target = _targets.FindTaintedAshTarget(selector);
        _world.RegisterChange(
            new FireSimChange(
                CellIndex: target.CellIndex,
                SetAsh: QaTaintedAshAmount,
                SetAshContamination: QaTaintedAshContamination),
            "qa_tainted_ash_stimulus");

        return new TimberbornQaDeltaStimulusResult(
            selector,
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

        var grid = _world.RequireInitializedGrid();
        var target = targetProvider.FindSelectedTreeTarget(grid, _world.ImportedTargets);
        if (!IsBurnableImportedTarget(target) || target.MaterialClass != WildfireMaterialClass.Tree)
        {
            throw new InvalidOperationException(
                "The selected Timberborn entity did not resolve to a burnable imported tree field target.");
        }

        return RegisterIgnitionCluster(grid, Selectors.SelectedTree, target, "qa_selected_tree_delta_stimulus");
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
        string targetSelector = Selectors.Default)
    {
        _ = _world.RequireInitializedGrid();
        string selector = Selectors.Normalize(targetSelector);
        var target = _targets.FindWaterSuppressionTarget(selector);
        _world.RegisterChange(
            new FireSimChange(CellIndex: target.CellIndex, SetWater: QaWaterSuppressionWater),
            "qa_water_suppression");

        return new TimberbornQaWaterSuppressionStimulusResult(
            selector,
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
        var selectedTarget = _targets.FindAshWaterTarget(normalizedTarget);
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
        FireGrid grid, string selector, CropExposureTarget target)
    {
        var (x, y, z) = grid.FromIndex(target.CellIndex);
        var cycle = _exposure.Start(new(
            target.CellIndex, x, y, z,
            QaDeltaStimulusCell,
            target.TargetSource,
            QaDeltaStimulusSustainedHeatCycleCount));

        return new TimberbornQaDeltaStimulusResult(
            selector,
            target.CellIndex, x, y, z,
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
        string selector,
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
        bool queueToxicSmoke = selector == Selectors.ToxicBeaverExposure;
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
            selector,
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

    private TimberbornQaDeltaStimulusResult RegisterIgnitionCluster(
        FireGrid grid, string selector, TimberbornImportedFieldTarget target, string source)
    {
        bool forceBurn = selector == Selectors.ContaminatedTree;
        var (x, y, z) = grid.FromIndex(target.CellIndex);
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
        return new(selector, target.CellIndex, target.X, target.Y, target.Z,
            target.MaterialClass, target.CompanionTargetId, target.InitialCell,
            QaIgnitionHeat, QueuedHeatChangeCount: changes.Length);
    }

    private TimberbornQaDeltaStimulusResult RegisterBurnDamageProbe(
        string selector, TimberbornQaBurnDamageProbeTarget target, string source)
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

        var field = target.FieldTarget;
        return new(selector, field.CellIndex, field.X, field.Y, field.Z,
            field.MaterialClass, field.CompanionTargetId, field.InitialCell,
            QaIgnitionHeat, QueuedHeatChangeCount: 2,
            BurnDamageTargetKey: target.State.TargetKey.StableId,
            BurnDamageSpecId: target.State.SpecId,
            BurnDamageTargetKind: target.State.TargetKind,
            BurnDamageRemainingCapacity: target.State.RemainingCapacity,
            BurnDamageProbeFuel: target.ProbeFuel,
            BurnDamageSpendFuel: target.SpendFuel);
    }

    private TimberbornQaDeltaStimulusResult RegisterDirectConsequenceTargetProbe(TimberbornQaDirectConsequenceTarget target)
    {
        const string source = "qa_direct_consequence_target_stimulus";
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

        return new(target.Kind, target.CellIndex, target.X, target.Y, target.Z,
            WildfireMaterialClass.Infrastructure, CompanionTargetId: 0, target.InitialCell,
            QaIgnitionHeat, QueuedHeatChangeCount: 2,
            DirectTargetKind: target.Kind,
            DirectTargetStableId: target.StableId,
            DirectTargetScannedCellCount: target.ScannedCellCount);
    }

    private void ScheduleFuelSpend(string source, FireSimChange initial, byte remainingFuel)
    {
        _world.RegisterChange(initial, source, shouldLog: false);
        _pendingFuelSpend = initial with { SetFuel = remainingFuel };
        _world.LogRegisteredChanges(source, 1);
    }
}
