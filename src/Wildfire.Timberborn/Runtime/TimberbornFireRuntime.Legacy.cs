using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

// Saves without native material ownership keep the cell importer and its
// damage service. A new settlement always starts with an owned session.
public sealed partial class TimberbornFireRuntime
{
    private sealed record LegacySession(TimberbornBurnDamageService Damage, TimberbornWorldCellImportSummary Summary);

    private sealed record LegacyBodySinks(
        TimberbornBurnDamageService Damage,
        TimberbornBuildingBurnoutConsequenceSink Buildings,
        TimberbornStructureBurnDamageRollbackSink Rollback,
        TimberbornCropBurnConsequenceSink Crops,
        TimberbornTreeBurnConsequenceSink Trees,
        TimberbornStoredGoodBurnConsequenceSink Storage);

    private LegacySession? _legacySession;

    internal void InitializeLegacy(
        FireGrid grid,
        TimberbornWorldCellImportResult import,
        ITimberbornFireSimulatorFactory simulatorFactory,
        TimberbornLegacyBindings bindings,
        TimberbornBurnDamageService damage)
    {
        if (InitializationState != TimberbornRuntimeInitializationState.Initializing || _fireSystem is not null)
        {
            throw new InvalidOperationException("Runtime initialization must prepare a new session before readiness is published.");
        }

        if (HasOwnedSavedState) throw new InvalidOperationException("Owned authority cannot enter legacy initialization.");

        RunCompatibilityProbesIfNeeded();
        TimberbornCompatibilityRuntimeGate.ThrowIfRequiredProbesFailed(_compatibilityReport, _logSink);
        TimberbornQueuedFireSimHeatPulseSink heatPulseSink = new(grid);
        TimberbornQueuedStoredGoodContaminationPulseSink contaminationPulseSink = new(grid);
        var hazards = CreateStoredHazards(grid, bindings.Shared.BlastRadius, heatPulseSink, contaminationPulseSink);
        var bodies = new LegacyBodySinks(
            damage,
            new(bindings.BuildingBurnout),
            new(bindings.StructureRollback, logSink: _logSink, burnDamageTargets: damage),
            new(damage, bindings.CropBurn),
            new(damage, bindings.TreeBurn, _logSink),
            new(bindings.StoredInventory, hazards, logSink: _logSink, burnDamageTargets: damage));
        TimberbornFireSystem fireSystem = new(
            simulatorFactory,
            new TimberbornFireCellMapper(),
            _logSink,
            CreateDeltaConsumerSinks(bindings.Shared, damage, bodies));
        TimberbornGpuIndirectFireRenderer? renderer = null;
        _initializingGrid = grid;
        try
        {
            if (_persistence.LoadedSnapshot?.FireSim is { } fireSimSnapshot)
            {
                fireSystem.InitializeFromPersistentFireSimState(grid, import.Sources, import.MaterialFields, fireSimSnapshot);
            }
            else
            {
                fireSystem.Initialize(grid, import.Sources, import.MaterialFields);
            }

            if (!fireSystem.TryApplyPreset(_fireSimParameterPresetState.CurrentPreset))
            {
                throw new InvalidOperationException("The simulator cannot apply the selected fire preset.");
            }

            RestoreLegacyState(_persistence.LoadedSnapshot, damage);
            renderer = PrepareRenderer(fireSystem, grid);
            heatPulseSink.Attach(fireSystem);
            contaminationPulseSink.Attach(fireSystem);
            _observedCellsReader = fireSystem.Simulator as ITimberbornCellFieldReader ??
                throw new InvalidOperationException("Warden response requires native cell observations.");
            _observedTransportReader = fireSystem.Simulator as ITimberbornTransportFieldReader ??
                throw new InvalidOperationException("Warden response requires native smoke observations.");
            _resources.Attach(fireSystem.Simulator!);
            fireSystem.HostDispatch = _resources;
            ConfigureAlertGrid(grid);
            _gpuFieldRenderer.RefreshSoil(fireSystem.LastTick ?? 0, _ashFieldService.WorkedSoil, initial: true);
            TimberbornFixedCadenceFireDispatcher dispatcher = new(
                fireSystem, TimberbornFireCadence.Default, _logSink, IsAutoDispatchEnabled);
            LogLegacyBindings(TimberbornFireCadence.Default);
            _logSink.Info(
                $"wildfire_timberborn_runtime_simulator_initialized width={fireSystem.Width} height={fireSystem.Height} depth={fireSystem.Depth} {import.Summary.StatusToken}");

            // Commit only after every setup/restore operation has completed. All
            // access and dispatch remain gated by lifecycle Ready until we return.
            _bindings = bindings.Shared;
            _legacySession = new(damage, import.Summary);
            _fireSystem = fireSystem;
            _gpuIndirectRenderer = renderer;
            _explosiveInfrastructureHeatPulseSink = heatPulseSink;
            _storedGoodContaminationPulseSink = contaminationPulseSink;
            _dispatcher = dispatcher;
            _gameUpdateId = 0;
            _nativeBoundaryUpdates.Clear();
            _persistence.ReleaseRestoredSnapshot();
        }
        catch (Exception initializationFailure)
        {
            CleanupFailedPreparation(initializationFailure,
                () => renderer?.Dispose(),
                fireSystem.Dispose,
                heatPulseSink.Detach,
                contaminationPulseSink.Detach,
                ClearPreparedWorldState);
            throw;
        }
        finally
        {
            _initializingGrid = null;
        }
    }

    private TimberbornWildfirePersistenceSnapshot CaptureLegacyState()
    {
        return new TimberbornWildfirePersistenceSnapshot(
            TimberbornWildfirePersistenceSnapshot.CurrentPersistenceVersion,
            _fireSystem?.CapturePersistentFireSimState(),
            _ashFieldService.SaveSnapshot(),
            _beaverFieldBehaviorDispatcher.CaptureState(),
            TimberbornWildfirePersistenceCodec.CaptureConsequences(_legacySession?.Damage));
    }

    private void RestoreLegacyState(
        TimberbornWildfirePersistenceSnapshot? snapshot, TimberbornBurnDamageService damage)
    {
        if (snapshot is null)
        {
            return;
        }

        var consequenceRestore = TimberbornWildfirePersistenceCodec.RestoreConsequences(damage, snapshot.Consequences);
        if (consequenceRestore.LegacyUnmatchedDamagedTargets > 0)
            _logSink.Warning("wildfire_legacy_damage_identity_unrestorable " +
                $"targets={consequenceRestore.LegacyUnmatchedDamagedTargets} policy=skip_unmatched_damage " +
                "reason=runtime_object_hashes_cannot_identify_reloaded_entities");
        TimberbornWildfirePersistenceCodec.RestoreAshState(_ashFieldService, snapshot, CurrentDayNumber());
        RestoreBeaverState(snapshot.BeaverBehavior);
        _logSink.Info(
            "wildfire_timberborn_persistence_runtime_state_restored " +
            $"ash_entries={snapshot.AshField.Entries.Count} " +
            $"beaver_behavior_entries={snapshot.BeaverBehavior.Entries.Count} " +
            $"consequence_burn_damage_entries={snapshot.Consequences.BurnDamageStates.Count}");
    }

    private void LogLegacyBindings(TimberbornFireCadence cadence)
    {
        _logSink.Info($"wildfire_timberborn_runtime_configured cadence_interval_ms={cadence.Interval.TotalMilliseconds:F0}");
        foreach (string lane in new[]
        {
            "debug_visual_state",
            "gpu_field_renderer",
            "player_fire_alert",
            "building_burnout_access_block",
            "crop_burn_consequences",
            "tree_burn_consequences",
            "structure_burn_damage_rollback",
            "stored_goods_burn",
            "explosive_infrastructure",
            "detonator_fire_safety",
            "tunnel_fire",
            "path_infrastructure_fire",
            "power_infrastructure_fire",
            "water_infrastructure_fire",
            "ash_field",
        })
        {
            _logSink.Info($"wildfire_timberborn_delta_consequence_sink_bound lane={lane}");
        }
    }
}
