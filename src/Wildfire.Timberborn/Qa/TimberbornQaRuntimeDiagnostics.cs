using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

// Translate the live runtime into the stable command protocol only on demand.
// In particular, an unloaded world must not retain the last world's readings.
internal sealed class TimberbornQaRuntimeDiagnostics :
    ITimberbornQaCommandStateProvider, ITimberbornQaSimulatorPreflight, ITimberbornQaAshCellProbe
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly PlantRegistrationSurvey _plants = new();
    private readonly TimberbornSelectedCropTargetProvider _crops;

    internal TimberbornQaRuntimeDiagnostics(TimberbornFireRuntime runtime, TimberbornSelectedCropTargetProvider crops)
    {
        _runtime = runtime;
        _crops = crops;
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

    public TimberbornQaAshCellProbeResult InspectAshCell(int cellIndex)
    {
        if (_runtime.FireSystem is not { IsInitialized: true } fireSystem ||
            fireSystem.Width is null ||
            fireSystem.Height is null ||
            fireSystem.Depth is null)
        {
            return InvalidAshCellProbeResult(cellIndex);
        }

        FireGrid grid = new(fireSystem.Width.Value, fireSystem.Height.Value, fireSystem.Depth.Value);
        if (cellIndex < 0 || cellIndex >= grid.CellCount)
        {
            return InvalidAshCellProbeResult(cellIndex);
        }

        TimberbornFireSimPersistenceSnapshot? snapshot = fireSystem.CapturePersistentFireSimState();
        if (snapshot?.TransportFields is not { Count: > 0 } transportFields ||
            cellIndex >= transportFields.Count)
        {
            return InvalidAshCellProbeResult(cellIndex);
        }

        uint packedTransport = transportFields[cellIndex];
        WildfireTransportFieldState transport = WildfireTransportFieldState.Unpack(packedTransport);
        (int x, int y, int z) = grid.FromIndex(cellIndex);
        bool hasEntry = _runtime.TryReadAsh(cellIndex, out TimberbornAshFieldEntry entry);

        return new TimberbornQaAshCellProbeResult(
            cellIndex,
            IsValid: true,
            X: x,
            Y: y,
            Z: z,
            PackedTransport: packedTransport,
            Steam: transport.Steam,
            Smoke: transport.Smoke,
            SmokeContamination: transport.SmokeContamination,
            Ash: transport.Ash,
            AshContamination: transport.AshContamination,
            Source: transport.Source,
            ReadModelPresent: hasEntry,
            ReadModelStrength: hasEntry ? entry.Strength : null,
            ReadModelQuality: hasEntry ? entry.Quality.ToString() : null);
    }

    private static TimberbornQaAshCellProbeResult InvalidAshCellProbeResult(int cellIndex)
    {
        return new TimberbornQaAshCellProbeResult(
            cellIndex,
            IsValid: false,
            X: null,
            Y: null,
            Z: null,
            PackedTransport: null,
            Steam: null,
            Smoke: null,
            SmokeContamination: null,
            Ash: null,
            AshContamination: null,
            Source: false,
            ReadModelPresent: false,
            ReadModelStrength: null,
            ReadModelQuality: null);
    }
}
