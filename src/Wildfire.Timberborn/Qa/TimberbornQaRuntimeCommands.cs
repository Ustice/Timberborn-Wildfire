using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;

namespace Wildfire.Timberborn.Qa;

// Resolve the live simulation and bindings at command time. A world can
// still be waiting for initialization when the file bridge starts.
public sealed class TimberbornQaRuntimeCommands : IQaWorldChanges, ILoadableSingleton, IUnloadableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly TimberbornQaRuntimeDiagnostics _diagnostics;
    private readonly EntityRegistry _entityRegistry;
    private readonly ITimberbornBeaverPositionProvider _positions;
    private readonly IBlockService _blocks;
    private readonly TimberbornPlayerFireAlertCameraFocus _playerFireAlertCameraFocus;
    private readonly TimberbornFireSimParameterPresetState _fireSimParameterPresetState;
    private readonly TimberbornSelectedTreeTargetProvider _selectedTreeTargetProvider;
    private readonly TimberbornSelectedCropTargetProvider _selectedCropTargetProvider;
    private readonly ITimberbornFireLogSink _logSink = new UnityTimberbornFireLogSink();

    public TimberbornQaRuntimeCommands(TimberbornFireRuntime runtime, EntitySelectionService selection,
        EntityRegistry entities, IBlockService blocks, TimberbornPlayerFireAlertCameraFocus camera,
        TimberbornFireSimParameterPresetState presets, ITimberbornBeaverPositionProvider positions)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _entityRegistry = entities;
        _positions = positions;
        _blocks = blocks;
        _playerFireAlertCameraFocus = camera;
        _fireSimParameterPresetState = presets;
        _selectedTreeTargetProvider = new(selection);
        _selectedCropTargetProvider = new(selection);
        _diagnostics = new(runtime, _selectedCropTargetProvider, entities, _logSink);
    }

    public void Load()
    {
#if WILDFIRE_STEP_MESSAGES
        _runtime.TracingAsh += _diagnostics.SurveyGathererRange;
#endif
    }

    public void Unload()
    {
#if WILDFIRE_STEP_MESSAGES
        _runtime.TracingAsh -= _diagnostics.SurveyGathererRange;
#endif
        _diagnostics.ClearSurvey();
    }

    internal TimberbornQaCommandBridge CreateBridge(
        ITimberbornQaSoilMoistureMapProbe soilMoistureMapProbe, ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access, ITimberbornQaBorrowedDuty borrowedDuty, ITimberbornQaSession session)
    {
        if (soilMoistureMapProbe is null) throw new ArgumentNullException(nameof(soilMoistureMapProbe));
        var handlers = new QaCommandHandlers(this)
        {
            Soil = soilMoistureMapProbe,
            Ash = _diagnostics,
            Duty = borrowedDuty,
            Session = session,
        };
        return new TimberbornQaCommandBridge(_diagnostics, logSink, access, handlers);
    }

    public TimberbornQaDeltaStimulusResult QueueDeltaStimulus(string targetSelector)
    {
        var fire = _runtime.RequireFireSystem();
        var selector = Selectors.Normalize(targetSelector);
        var result = QueueTarget(fire, selector);
        if (selector == Selectors.ContaminatedTree)
            _playerFireAlertCameraFocus.FocusCell(result.CellIndex);

        _logSink.Info(QaStimulusText.Event(result));
        return result;
    }

    private TimberbornQaDeltaStimulusResult QueueTarget(TimberbornFireSystem fire, string selector)
    {
        switch (Selectors.Source(selector))
        {
            case QaDeltaSource.SelectedTree:
                return fire.Qa.QueueQaSelectedTreeDeltaStimulus(_selectedTreeTargetProvider);
            case QaDeltaSource.Beaver:
                var target = TimberbornBeaverFieldExposureQaTarget.Select(fire.RequireInitializedGrid(), _positions);
                return fire.Qa.QueueQaDeltaStimulus(selector, beaverExposureTarget: target);
            case QaDeltaSource.Plants:
                return QaCropProbe.Queue(fire, selector, _runtime.CurrentDamage, _selectedCropTargetProvider, _logSink);
            case QaDeltaSource.Damage:
                return fire.Qa.QueueQaDeltaStimulus(selector, _runtime.CurrentDamage?.States);
            case QaDeltaSource.Placed:
                var bindings = _runtime.Bindings;
                return fire.Qa.QueueQaDeltaStimulus(selector,
                    explosiveInfrastructureTargetApi: bindings?.ExplosiveInfrastructure,
                    detonatorFireSafetyTargetApi: bindings?.DetonatorSafety,
                    tunnelFireTargetApi: bindings?.TunnelFire);
            default:
                return fire.Qa.QueueQaDeltaStimulus(selector);
        }
    }

    public TimberbornQaBuildingBurnoutStimulusResult QueueBuildingBurnoutStimulus()
    {
        if (_runtime.Bindings is null)
            throw new InvalidOperationException(
                "QA building burnout stimulus requires a Timberborn pausable building target provider.");

        var targets = new TimberbornQaBuildingBurnoutStimulusTargets(_blocks);
        var result = _runtime.RequireFireSystem().Qa.QueueBuildingBurnoutQaStimulus(targets);
        _logSink.Info(QaStimulusText.Event(result));
        return result;
    }

    public TimberbornQaWaterSuppressionStimulusResult QueueWaterSuppressionStimulus(string targetSelector)
    {
        var result = _runtime.RequireFireSystem().Qa.QueueWaterSuppressionQaStimulus(targetSelector);
        _logSink.Info(QaStimulusText.Event(result));
        return result;
    }

    public TimberbornQaAshWaterStimulusResult QueueAshWaterStimulus(string target)
    {
        var result = _runtime.RequireFireSystem().Qa.QueueAshWaterQaStimulus(target);
        _logSink.Info(QaStimulusText.Event(result));
        return result;
    }

    public TimberbornQaBurnDurationStimulusResult QueueBurnDurationStimulus(string target)
    {
        var result = _runtime.RequireFireSystem().Qa.QueueBurnDurationQaStimulus(target);
        _logSink.Info(QaStimulusText.Event(result));
        return result;
    }

    public TimberbornQaFireSimParameterPresetResult SelectFireSimParameterPreset(string presetName)
    {
        var preset = _fireSimParameterPresetState.Select(presetName);
        var result = new TimberbornQaFireSimParameterPresetResult(preset.Name, preset.Parameters);
        _logSink.Info(QaStimulusText.Event(result));
        if (_runtime.FireSystem is { } fireSystem)
        {
            bool applied = fireSystem.TryApplyPreset(_fireSimParameterPresetState.CurrentPreset);
            _logSink.Info(QaStimulusText.PresetApplied(result, applied));
        }

        return result;
    }

    public TimberbornQaInventoryAdjustmentResult AdjustInventory(string profile)
    {
        if (_runtime.Bindings is null)
            throw new InvalidOperationException(
                "QA inventory adjustment is unavailable until the Timberborn fire runtime is initialized.");

        var result = new TimberbornQaInventoryAdjustmentApi(_entityRegistry).AdjustInventory(profile);
        _logSink.Info(QaStimulusText.Event(result));
        return result;
    }

    public TimberbornQaStoredMaterialStimulusResult QueueStoredMaterialStimulus(string target)
    {
        var selector = TimberbornQaStoredMaterialStimulusTargets.Normalize(target);
        var fire = _runtime.RequireFireSystem();
        var grid = fire.RequireInitializedGrid();
        var stocks = TimberbornQaInventoryAdjustmentApi.FindStoredMaterialTargets(_entityRegistry, grid, selector);
        var result = QaStoredMaterialProbe.Queue(selector, grid, stocks,
            _runtime.TryAllowExternalChange, fire.RegisterChange);
        if (result.Targets.Count > 0) _logSink.Info(QaStimulusText.Event(result));
        return result;
    }
}
