using Wildfire.Core;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;
using static Wildfire.Timberborn.Qa.TimberbornQaTargetSelector;

namespace Wildfire.Timberborn.Qa;

/// <summary>Owns QA target selection, forced stimuli, and evidence accounting around simulator ticks.</summary>
public sealed class TimberbornQaController
{
    private readonly QaDamageProbe _damage;
    private readonly QaBurnDurationTrial _duration;
    private readonly QaExposureCycles _exposure;
    private readonly ITimberbornQaWorld _world;
    private readonly TimberbornQaTargetSelector _targets;

    internal TimberbornQaController(ITimberbornQaWorld world, ITimberbornFireLogSink logSink)
    {
        _world = world;
        _damage = new(world, logSink);
        _duration = new(logSink);
        _exposure = new(world, logSink);
        _targets = new TimberbornQaTargetSelector(() => world.ImportedTargets, logSink);
    }

    public TimberbornQaBurnDurationProofState BurnDurationProofState => _duration.State;
    public TimberbornQaDeltaStimulusSustainedHeatState? QaDeltaStimulusSustainedHeatState => _exposure.State;

    internal void Reset()
    {
        _damage.Reset();
        _exposure.Reset();
        _duration.Reset();
    }

    // A pending damage probe can defer a repeat. Exposure can share the step.
    internal void BeforeHeatRepeat() => _damage.PrepareTick();

    internal void AfterHeatRepeat(string? repeatedSource)
    {
        _duration.PrepareTick(repeatedSource);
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
        switch (Selectors.Source(selector))
        {
            case QaDeltaSource.Beaver:
                return _exposure.StartBeaver(grid, selector, beaverExposureTarget, _targets.Imported);
            case QaDeltaSource.Plants:
                return QueuePlant(grid, selector, burnDamageTargets, selectedCropTarget);
            case QaDeltaSource.Placed:
                var placed = _targets.FindDirectConsequenceTarget(grid, selector,
                    explosiveInfrastructureTargetApi, detonatorFireSafetyTargetApi, tunnelFireTargetApi);
                return _damage.Start(placed);
            case QaDeltaSource.Damage:
                var owner = _targets.FindBurnDamageProbeTarget(grid, selector, burnDamageTargets);
                return _damage.Start(selector, owner, "qa_burn_damage_stimulus");
            default:
                return QueueImported(grid, selector);
        }
    }

    private TimberbornQaDeltaStimulusResult QueuePlant(FireGrid grid, string selector,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>? burnDamageTargets,
        TimberbornQaSelectedCropTarget? selectedCropTarget)
    {
        // Explicit crop and bush probes spend fuel on a registered owner.
        // The default instead holds heat on a cell, even without an owner.
        if (selector is Selectors.Crop or Selectors.Bush && burnDamageTargets is not null)
        {
            var (crop, source) = _targets.FindCropBurnDamageProbeTarget(grid, selector, burnDamageTargets, selectedCropTarget);
            var receipt = _damage.Start(selector, crop, "qa_crop_burn_damage_stimulus");
            var summary = TimberbornCropBurnTargetClassifier.SummarizeRegisteredTargets(burnDamageTargets.Values);
            return receipt with
            {
                TargetSource = source,
                RegisteredBurnDamageTargetCount = burnDamageTargets.Count,
                RegisteredCropBurnTargetCount = summary.TargetCount,
                RegisteredCropBurnOwnedCellCount = summary.OwnedCellCount,
            };
        }

        if (selector is Selectors.Default or Selectors.Crop &&
            FindCropDeltaStimulusTarget(grid, burnDamageTargets, selectedCropTarget) is { } exposure)
            return _exposure.StartCrop(grid, selector, exposure);

        return QueueImported(grid, selector);
    }

    private TimberbornQaDeltaStimulusResult QueueImported(FireGrid grid, string selector)
    {
        if (selector == Selectors.TaintedAsh) return QueueTaintedAshDeltaStimulus(selector);
        return RegisterIgnitionCluster(grid, selector, _targets.Imported.Ignition(grid, selector), "qa_delta_stimulus");
    }

    private TimberbornQaDeltaStimulusResult QueueTaintedAshDeltaStimulus(string selector)
    {
        var target = _targets.Imported.TaintedAsh(selector);
        var result = new TimberbornQaDeltaStimulusResult(
            selector, target.CellIndex, target.X, target.Y, target.Z,
            target.MaterialClass, target.CompanionTargetId, target.InitialCell,
            SetHeat: 0, QueuedHeatChangeCount: 0,
            SetAsh: QaTaintedAshAmount, SetAshContamination: QaTaintedAshContamination,
            QueuedAshChangeCount: 1, TargetSource: "qa_tainted_ash_field");
        _world.RegisterChange(new(result.CellIndex, SetAsh: result.SetAsh,
            SetAshContamination: result.SetAshContamination), "qa_tainted_ash_stimulus");
        return result;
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
        if (!QaImportedTargets.IsBurnable(target) || target.MaterialClass != WildfireMaterialClass.Tree)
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
        var target = _targets.Imported.WaterSuppression(selector);
        bool badwater = target.MaterialClass == WildfireMaterialClass.Badwater;
        var result = new TimberbornQaWaterSuppressionStimulusResult(
            selector, target.CellIndex, target.X, target.Y, target.Z,
            target.MaterialClass, target.CompanionTargetId, target.InitialCell,
            QaWaterSuppressionWater, QueuedWaterChangeCount: 1,
            TargetSoilContamination: target.SoilContamination,
            IsAffectedCellContaminated: target.SoilContamination > 0,
            IsContaminatedSuppressionInput: badwater, IsBadwaterSuppressionInput: badwater);
        _world.RegisterChange(new(result.CellIndex, SetWater: result.SetWater), "qa_water_suppression");
        return result;
    }

    public TimberbornQaAshWaterStimulusResult QueueAshWaterQaStimulus(string target)
    {
        _ = _world.RequireInitializedGrid();
        string quality = TimberbornQaAshWaterStimulusTargets.Normalize(target);
        var cell = _targets.Imported.AshWater(quality);
        bool tainted = quality == TimberbornQaAshWaterStimulusTargets.Tainted;
        var result = new TimberbornQaAshWaterStimulusResult(
            quality, quality, cell.CellIndex, cell.X, cell.Y, cell.Z,
            cell.MaterialClass, cell.CompanionTargetId, cell.InitialCell,
            SetAsh: QaTaintedAshAmount, SetAshContamination: tainted ? QaTaintedAshContamination : (byte)0,
            SetWater: QaWaterSuppressionWater, QueuedAshChangeCount: 1, QueuedWaterChangeCount: 1,
            ExpectedWaterTaintAttemptCount: tainted ? 1 : 0, ExpectedWaterTaint: tainted);
        _world.RegisterChange(new(result.CellIndex, SetAsh: result.SetAsh,
            SetAshContamination: result.SetAshContamination, SetWater: result.SetWater), "qa_ash_water_stimulus");
        return result;
    }

    public TimberbornQaBurnDurationStimulusResult QueueBurnDurationQaStimulus(string target)
    {
        FireGrid grid = _world.RequireInitializedGrid();
        TimberbornQaBurnDurationStimulusTarget selectedTarget =
            TimberbornQaBurnDurationStimulusTargets.SelectTarget(grid, _world.ImportedTargets, target);
        return _duration.Start(selectedTarget, _world);
    }

    private TimberbornQaDeltaStimulusResult RegisterIgnitionCluster(
        FireGrid grid, string selector, TimberbornImportedFieldTarget target, string source)
    {
        bool forceBurn = selector == Selectors.ContaminatedTree;
        var changes = _targets.Imported.IgnitionCluster(grid, target.CellIndex, forceBurn)
            .Select(cell => forceBurn
                ? new FireSimChange(CellIndex: cell.CellIndex, SetFuel: QaIgnitionFuel, SetHeat: QaIgnitionHeat,
                    SetFlammability: QaIgnitionFlammability, SetWater: QaIgnitionWater, SetBurningLevel: 7)
                : new FireSimChange(CellIndex: cell.CellIndex, SetHeat: QaIgnitionHeat))
            .ToArray();

        if (changes.Length == 0)
            throw new InvalidOperationException(forceBurn
                ? "No imported burnable field targets were found for the QA forced ignition cluster."
                : "No imported burnable field targets were found for the QA ignition cluster.");

        _world.SustainedIgnition.Queue(changes, source);
        return new(selector, target.CellIndex, target.X, target.Y, target.Z,
            target.MaterialClass, target.CompanionTargetId, target.InitialCell,
            QaIgnitionHeat, QueuedHeatChangeCount: changes.Length);
    }
}
