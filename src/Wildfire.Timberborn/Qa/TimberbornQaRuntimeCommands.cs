using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

// Resolve the live simulation and bindings at command time. A world can
// still be waiting for initialization when the file bridge starts.
public sealed class TimberbornQaRuntimeCommands :
    ITimberbornQaDeltaStimulus,
    ITimberbornQaBuildingBurnoutStimulus,
    ITimberbornQaWaterSuppressionStimulus,
    ITimberbornQaAshWaterStimulus,
    ITimberbornQaBurnDurationStimulus,
    ITimberbornQaFireSimParameterPresetSelector,
    ITimberbornQaInventoryAdjuster,
    ITimberbornQaStoredMaterialStimulus
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly EntityRegistry _entityRegistry;
    private readonly IBlockService _blocks;
    private readonly TimberbornPlayerFireAlertCameraFocus _playerFireAlertCameraFocus;
    private readonly TimberbornFireSimParameterPresetState _fireSimParameterPresetState;
    private readonly TimberbornSelectedTreeTargetProvider _selectedTreeTargetProvider;
    private readonly TimberbornSelectedCropTargetProvider _selectedCropTargetProvider;
    private readonly ITimberbornFireLogSink _logSink = new UnityTimberbornFireLogSink();

    public TimberbornQaRuntimeCommands(TimberbornFireRuntime runtime, EntitySelectionService selection,
        EntityRegistry entities, IBlockService blocks, TimberbornPlayerFireAlertCameraFocus camera,
        TimberbornFireSimParameterPresetState presets)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _entityRegistry = entities;
        _blocks = blocks;
        _playerFireAlertCameraFocus = camera;
        _fireSimParameterPresetState = presets;
        _selectedTreeTargetProvider = new(selection);
        _selectedCropTargetProvider = new(selection);
    }

    internal TimberbornQaCommandBridge CreateBridge(
        ITimberbornQaSoilMoistureMapProbe soil, ITimberbornQaCommandLogSink log,
        TimberbornQaCommandAccess access, ITimberbornQaBorrowedDuty borrowedDuty, ITimberbornQaSession session)
    {
        var diagnostics = new TimberbornQaRuntimeDiagnostics(_runtime, _selectedCropTargetProvider);
        return new TimberbornQaCommandBridge(
            stateProvider: diagnostics,
            deltaStimulus: this,
            buildingBurnoutStimulus: this,
            waterSuppressionStimulus: this,
            burnDurationStimulus: this,
            fireSimParameterPresetSelector: this,
            soilMoistureMapProbe: soil,
            logSink: log,
            ashCellProbe: diagnostics,
            ashWaterStimulus: this,
            inventoryAdjuster: this,
            storedMaterialStimulus: this,
            access: access,
            borrowedDuty: borrowedDuty,
            session: session);
    }

    public TimberbornQaDeltaStimulusResult QueueDeltaStimulus(string targetSelector)
    {
        var fire = _runtime.RequireFireSystem();
        var bindings = _runtime.Bindings;
        string normalizedSelector = TimberbornQaFieldTargetSelectors.Normalize(targetSelector);
        TimberbornBeaverFieldExposureQaTarget? beaverExposureTarget =
            normalizedSelector is TimberbornQaFieldTargetSelectors.BeaverExposure or
                TimberbornQaFieldTargetSelectors.ToxicBeaverExposure
                ? TimberbornBeaverFieldExposureQaTarget.Select(fire.RequireInitializedGrid(), _runtime.BeaverPositions)
                : null;
        TimberbornQaDeltaStimulusResult result = normalizedSelector == TimberbornQaFieldTargetSelectors.SelectedTree
            ? fire.Qa.QueueQaSelectedTreeDeltaStimulus(_selectedTreeTargetProvider)
            : fire.Qa.QueueQaDeltaStimulus(
                normalizedSelector,
                _runtime.CurrentDamage?.States,
                bindings?.ExplosiveInfrastructure,
                bindings?.DetonatorSafety,
                bindings?.TunnelFire,
                normalizedSelector is TimberbornQaFieldTargetSelectors.Default or
                    TimberbornQaFieldTargetSelectors.Crop or
                    TimberbornQaFieldTargetSelectors.Bush
                    ? FindOrRegisterSelectedCropTarget(fire.RequireInitializedGrid())
                    : null,
                beaverExposureTarget);
        if (normalizedSelector == TimberbornQaFieldTargetSelectors.ContaminatedTree)
        {
            _playerFireAlertCameraFocus.FocusCell(result.CellIndex);
        }

        _logSink.Info(QaStimulusText.Event(result));
        return result;
    }

    private TimberbornQaSelectedCropTarget? FindOrRegisterSelectedCropTarget(FireGrid grid)
    {
        if (_runtime.CurrentDamage is not { } burnDamageService)
        {
            return null;
        }

        try
        {
            return _selectedCropTargetProvider.FindSelectedTarget(grid, burnDamageService.States);
        }
        catch (InvalidOperationException) when (burnDamageService.States.Count == 0)
        {
            TimberbornLiveCropBurnDamageTargets selectedTargets =
                _selectedCropTargetProvider.CollectSelectedTargets(grid);
            if (selectedTargets.Registrations.Count == 0)
            {
                throw;
            }

            TimberbornBurnDamageRegistrationSummary registrationSummary = burnDamageService.RegisterTargets(
                grid,
                selectedTargets.Registrations,
                selectedTargets.Descriptors);
            _logSink.Info(QaStimulusText.CropRegistered(registrationSummary));

            return _selectedCropTargetProvider.FindSelectedTarget(grid, burnDamageService.States);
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
        var result = _fireSimParameterPresetState.SelectFireSimParameterPreset(presetName);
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
        string normalizedTarget = TimberbornQaStoredMaterialStimulusTargets.Normalize(target);
        TimberbornFireSystem fireSystem = _runtime.RequireFireSystem();
        FireGrid grid = fireSystem.RequireInitializedGrid();
        TimberbornQaStoredMaterialInventoryTarget[] targets =
            TimberbornQaInventoryAdjustmentApi.FindStoredMaterialTargets(_entityRegistry, grid, normalizedTarget);
        if (targets.Length == 0)
        {
            throw new InvalidOperationException(
                $"No stocked stored-material inventory targets were found for QA target '{normalizedTarget}'. Run qa-adjust-inventory stored-materials first and keep the loaded save command-responsive.");
        }

        int[] queuedCellIndices = targets
            .SelectMany(static storedTarget => storedTarget.CellIndices)
            .Distinct()
            .OrderBy(static cellIndex => cellIndex)
            .ToArray();
        if (!_runtime.TryAllowExternalChange("qa_stored_material_stimulus", queuedCellIndices.Length))
        {
            return new TimberbornQaStoredMaterialStimulusResult(
                normalizedTarget,
                SetHeat: 15,
                QueuedHeatChangeCount: 0,
                Targets: Array.Empty<TimberbornQaStoredMaterialStimulusQueuedTarget>());
        }

        foreach (int index in queuedCellIndices)
            fireSystem.RegisterChange(new FireSimChange(CellIndex: index, SetHeat: 15));

        TimberbornQaStoredMaterialStimulusQueuedTarget[] queuedTargets = targets
            .Select(storedTarget =>
            {
                int cellIndex = storedTarget.CellIndices.First();
                (int x, int y, int z) = grid.FromIndex(cellIndex);
                return new TimberbornQaStoredMaterialStimulusQueuedTarget(
                    storedTarget.TargetKey,
                    storedTarget.TargetSpecId,
                    storedTarget.GoodId,
                    storedTarget.StockBefore,
                    cellIndex,
                    x,
                    y,
                    z,
                    storedTarget.CellIndices.Count);
            })
            .ToArray();

        TimberbornQaStoredMaterialStimulusResult result = new(
            normalizedTarget,
            SetHeat: 15,
            QueuedHeatChangeCount: queuedCellIndices.Length,
            queuedTargets);
        _logSink.Info(QaStimulusText.Event(result));
        return result;
    }
}
