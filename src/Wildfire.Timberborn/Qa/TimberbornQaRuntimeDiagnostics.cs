using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.Qa;

// Translate the live runtime into the stable command protocol only on demand.
// In particular, an unloaded world must not retain the last world's readings.
internal sealed class TimberbornQaRuntimeDiagnostics :
    ITimberbornQaCommandStateProvider, ITimberbornQaSimulatorPreflight, ITimberbornQaAshCellProbe
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly PlantRegistrationSurvey _plants = new();
    private readonly TimberbornSelectedCropTargetProvider _crops;
    private readonly EntityRegistry _entities;
    private readonly ITimberbornFireLogSink _logSink;
    private GathererRangeSurvey? _gathererSurvey;

    internal TimberbornQaRuntimeDiagnostics(TimberbornFireRuntime runtime, TimberbornSelectedCropTargetProvider crops,
        EntityRegistry entities, ITimberbornFireLogSink logSink)
    {
        _runtime = runtime;
        _crops = crops;
        _entities = entities;
        _logSink = logSink;
    }

    public bool PrepareSimulatorChange()
    {
        if (!_runtime.IsWildfireEnabled()) return false;
        _runtime.SynchronizeCurrentTick();
        return true;
    }

    public TimberbornQaCommandState GetState()
    {
        var world = _runtime.DescribeWorld();
        if (_runtime.ReadySystem is not { } fire)
            return new(IsSimulatorIntegrated: false) { World = world, PersistentRestoreNoLiveFuelCellsCleared = 0 };

        var dispatch = fire.LastDeltaConsumerSummary;
        var contamination = fire.ContaminationFireSummary;
        var surface = fire.VisualFieldSurfaceState;
        var presentation = _runtime.ReadPresentation();
        var damage = _runtime.CurrentDamage;

        return new(IsSimulatorIntegrated: true)
        {
            World = world,
            Dispatch = dispatch,
            Contamination = contamination,
            VisualSurface = surface,
            Alerts = presentation.Alerts,
            SmokeHeight = presentation.SmokeHeight,
            Renderer = presentation.Renderer,
            BurnDuration = fire.ActiveQa?.BurnDurationProofState ?? TimberbornQaBurnDurationProofState.Placeholder,
            Exposure = _runtime.LastExposure,
            Behavior = _runtime.BeaverBehavior,
            Registration = damage?.LastRegistrationSummary ?? TimberbornBurnDamageRegistrationSummary.Empty,
            Plants = _plants.Read(damage),
            SustainedHeat = fire.ActiveQa?.QaDeltaStimulusSustainedHeatState,
            SelectedCrop = _crops.LastDiagnostics,

            // Reading ash synchronizes the current tick. Take live counters afterward.
            Ash = _runtime.ReadAsh(fire.LastTick ?? 0),
            Gatherers = ReadGatherers(fire.LastTick ?? 0),
            Width = fire.Width,
            Height = fire.Height,
            Depth = fire.Depth,
            TickCount = fire.LastTick,
            QueuedChangeCount = fire.RegisteredChangeCountSinceLastDispatch,
            LastDeltaCount = fire.LastDeltaCount,
            LastDeltaConsumerDebugVisualCellCount = fire.DebugVisualCellCount,

            LastPositiveWaterChangedTick = fire.LastPositiveWaterChangedTick,
            LastPositiveWaterChangedCount = fire.LastPositiveWaterChangedCount,
            LastPositiveBuildingBurnoutAppliedTick = fire.LastPositiveBuildingBurnoutAppliedTick,
            LastPositiveBuildingBurnoutAppliedCount = fire.LastPositiveBuildingBurnoutAppliedCount,
            LastPositiveBurnDamageAppliedTick = fire.LastPositiveBurnDamageAppliedTick,
            LastPositiveBurnDamageAppliedTargetCount = fire.LastPositiveBurnDamageAppliedTargetCount,
            LastPositiveBurnDamageTotalDamageApplied = fire.LastPositiveBurnDamageTotalDamageApplied,
            LastPositiveStructureBurnDamageRollbackTick = fire.LastPositiveStructureBurnDamageRollbackTick,
            LastPositiveStructureBurnDamageRollbackUnfinishedStageCount = fire.LastPositiveStructureBurnDamageRollbackUnfinishedStageCount,
            LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount = fire.LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount,
            LastPositiveStructureBurnDamageRollbackTotalDamageApplied = fire.LastPositiveStructureBurnDamageRollbackTotalDamageApplied,
            PersistentRestoreNoLiveFuelCellsCleared = fire.LastPersistentRestoreNoLiveFuelCellsCleared
        };
    }

    internal void ClearSurvey() => _gathererSurvey = null;

    internal GathererRange ReadGatherers(uint tick)
    {
        if (!TimberbornStepLog.Enabled) SurveyGathererRange(tick);
        return _gathererSurvey?.Last ?? default;
    }

    // Only worker jobs collect ash. This survey counts flags near loose ash.
    // Step traces keep the sample published with the step. A player build
    // reads the current flag locations only for an explicit QA report.
    internal void SurveyGathererRange(uint tick)
    {
        try
        {
            _gathererSurvey ??= new GathererRangeSurvey(
                new TimberbornGathererPostFertileAshCollectionAdapter(_entities, () => _runtime.InitializedGrid).CountFlags);
            _gathererSurvey.Sample(_runtime.AshEntries);
            if (_gathererSurvey.Last.Deposits > 0) _logSink.StepInfo(_gathererSurvey.Last.ToLogToken(tick));
        }
        catch (Exception exception)
        {
            // A missing diagnostic cannot invalidate a completed inventory transaction.
            try
            {
                _logSink.Warning(
                    $"wildfire_timberborn_fertile_ash_apply_failed tick={tick} message={TimberbornLog.FormatToken(exception.Message)}");
            }
            catch { /* The warning sink is also unavailable. */ }
        }
    }

    public TimberbornQaAshCellProbeResult InspectAshCell(int cellIndex) =>
        TimberbornQaAshCellProbe.Inspect(_runtime.FireSystem, _runtime.AshEntries, cellIndex);
}
