using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    private sealed class RecordingStateProvider(TimberbornQaCommandState state) : ITimberbornQaCommandStateProvider
    {
        public int CallCount { get; private set; }

        public TimberbornQaCommandState GetState()
        {
            CallCount++;
            return state;
        }
    }

    private sealed class RecordingDeltaStimulus(TimberbornQaDeltaStimulusResult result) : ITimberbornQaDeltaStimulus
    {
        public int CallCount { get; private set; }

        public TimberbornQaDeltaStimulusResult QueueDeltaStimulus(string targetSelector)
        {
            CallCount++;
            TargetSelectors.Add(targetSelector);
            return result;
        }

        public List<string> TargetSelectors { get; } = [];
    }

    private sealed class RecordingAshCellProbe(TimberbornQaAshCellProbeResult result) : ITimberbornQaAshCellProbe
    {
        public List<int> CellIndices { get; } = [];

        public TimberbornQaAshCellProbeResult InspectAshCell(int cellIndex)
        {
            CellIndices.Add(cellIndex);
            return result;
        }
    }

    private sealed class RecordingInventoryAdjuster(TimberbornQaInventoryAdjustmentResult result)
        : ITimberbornQaInventoryAdjuster
    {
        public List<string> Profiles { get; } = [];

        public TimberbornQaInventoryAdjustmentResult AdjustInventory(string profile)
        {
            Profiles.Add(profile);
            return result;
        }
    }

    private sealed class RecordingStoredMaterialStimulus(TimberbornQaStoredMaterialStimulusResult result)
        : ITimberbornQaStoredMaterialStimulus
    {
        public List<string> Targets { get; } = [];

        public TimberbornQaStoredMaterialStimulusResult QueueStoredMaterialStimulus(string target)
        {
            Targets.Add(target);
            return result;
        }
    }

    private sealed class RecordingBuildingBurnoutStimulus(TimberbornQaBuildingBurnoutStimulusResult result)
        : ITimberbornQaBuildingBurnoutStimulus
    {
        public int CallCount { get; private set; }

        public TimberbornQaBuildingBurnoutStimulusResult QueueBuildingBurnoutStimulus()
        {
            CallCount++;
            return result;
        }
    }

    private sealed class RecordingWaterSuppressionStimulus(TimberbornQaWaterSuppressionStimulusResult result)
        : ITimberbornQaWaterSuppressionStimulus
    {
        public int CallCount { get; private set; }

        public TimberbornQaWaterSuppressionStimulusResult QueueWaterSuppressionStimulus(string targetSelector)
        {
            CallCount++;
            TargetSelectors.Add(targetSelector);
            return result;
        }

        public List<string> TargetSelectors { get; } = [];
    }

    private sealed class RecordingAshWaterStimulus(TimberbornQaAshWaterStimulusResult result)
        : ITimberbornQaAshWaterStimulus
    {
        public List<string> Targets { get; } = [];

        public TimberbornQaAshWaterStimulusResult QueueAshWaterStimulus(string target)
        {
            Targets.Add(target);
            return result;
        }
    }

    private sealed class RecordingBurnDurationStimulus(TimberbornQaBurnDurationStimulusResult result)
        : ITimberbornQaBurnDurationStimulus
    {
        public List<string> Targets { get; } = [];

        public TimberbornQaBurnDurationStimulusResult QueueBurnDurationStimulus(string target)
        {
            Targets.Add(target);
            return result;
        }
    }

    private sealed class RecordingFireSimParameterPresetSelector : ITimberbornQaFireSimParameterPresetSelector
    {
        public List<string> PresetNames { get; } = [];

        public TimberbornQaFireSimParameterPresetResult SelectFireSimParameterPreset(string presetName)
        {
            PresetNames.Add(presetName);
            return new TimberbornQaFireSimParameterPresetResult(
                presetName,
                TimberbornFireSimParameterPresets.All
                    .Single(preset => string.Equals(preset.Name, presetName, StringComparison.OrdinalIgnoreCase))
                    .Parameters);
        }
    }

    private sealed class RecordingSoilMoistureMapProbe(TimberbornQaSoilMoistureRangeResult range)
        : ITimberbornQaSoilMoistureMapProbe
    {
        public int CallCount { get; private set; }

        public TimberbornQaSoilMoistureRangeResult ScanSoilMoistureRange()
        {
            CallCount++;
            return range;
        }
    }

    private sealed class RecordingBuildingBurnoutTargetProvider(TimberbornQaBuildingBurnoutStimulusTarget target)
        : ITimberbornQaBuildingBurnoutStimulusTargetProvider
    {
        public int CallCount { get; private set; }

        public List<FireGrid> Grids { get; } = [];

        public TimberbornQaBuildingBurnoutStimulusTarget FindTarget(FireGrid grid)
        {
            CallCount++;
            Grids.Add(grid);
            return target;
        }
    }

    private sealed class RecordingExplosiveInfrastructureTargetApi(
        TimberbornExplosiveInfrastructureTarget? target = null) : ITimberbornExplosiveInfrastructureTargetApi
    {
        public int NativeTriggerCallCount { get; private set; }

        public TimberbornExplosiveInfrastructureTarget? ResolveTarget(
            TimberbornExplosiveInfrastructureConsequence consequence)
        {
            return target is not null && consequence.CellIndex == target.CellIndex
                ? target
                : null;
        }

        public TimberbornExplosiveInfrastructureNativeTriggerResult TriggerNative(
            TimberbornExplosiveInfrastructureTarget target,
            int delayTicks)
        {
            NativeTriggerCallCount++;
            return new TimberbornExplosiveInfrastructureNativeTriggerResult(
                TimberbornExplosiveInfrastructureNativeTriggerStatus.Triggered);
        }
    }

    private sealed class RecordingDetonatorFireSafetyTargetApi(
        TimberbornDetonatorFireSafetyTarget? target = null) : ITimberbornDetonatorFireSafetyTargetApi
    {
        public int DisableCallCount { get; private set; }

        public TimberbornDetonatorFireSafetyTarget? ResolveTarget(
            TimberbornDetonatorFireSafetyConsequence consequence)
        {
            return target is not null && consequence.CellIndex == target.CellIndex
                ? target
                : null;
        }

        public TimberbornDetonatorFireSafetyDisableResult DisableTarget(
            TimberbornDetonatorFireSafetyTarget target)
        {
            DisableCallCount++;
            return new TimberbornDetonatorFireSafetyDisableResult(
                TimberbornDetonatorFireSafetyDisableStatus.Disabled,
                RecoverabilityPreserved: true);
        }
    }

    private sealed class RecordingTunnelFireTargetApi(TimberbornTunnelFireTarget? target = null)
        : ITimberbornTunnelFireTargetApi
    {
        public int ExplodeCallCount { get; private set; }

        public TimberbornTunnelFireTarget? ResolveTarget(TimberbornTunnelFireConsequence consequence)
        {
            return target is not null && consequence.CellIndex == target.CellIndex
                ? target
                : null;
        }

        public TimberbornTunnelNativeExplodeResult ExplodeNative(TimberbornTunnelFireTarget target)
        {
            ExplodeCallCount++;
            return new TimberbornTunnelNativeExplodeResult(
                TimberbornTunnelNativeExplodeStatus.Applied,
                RecoverabilityPreserved: false);
        }
    }

    private sealed class RecordingLogSink : ITimberbornQaCommandLogSink
    {
        public List<string> InfoMessages { get; } = [];

        public List<string> WarningMessages { get; } = [];

        public void Info(string message)
        {
            InfoMessages.Add(message);
        }

        public void Warning(string message)
        {
            WarningMessages.Add(message);
        }
    }

    private sealed class RecordingSelectedTreeTargetProvider(int selectedCellIndex)
        : ITimberbornQaSelectedTreeTargetProvider
    {
        public TimberbornImportedFieldTarget FindSelectedTreeTarget(
            FireGrid grid,
            IReadOnlyList<TimberbornImportedFieldTarget> importedTargets)
        {
            return importedTargets
                .Where(target => target.CellIndex == selectedCellIndex)
                .Select(static target => (TimberbornImportedFieldTarget?)target)
                .FirstOrDefault() ??
                throw new InvalidOperationException("Expected selected imported target was not found.");
        }
    }

    private sealed class RecordingFireLogSink : ITimberbornFireLogSink
    {
        public List<string> InfoMessages { get; } = [];

        public List<string> WarningMessages { get; } = [];

        public void Info(string message)
        {
            InfoMessages.Add(message);
        }

        public void Warning(string message)
        {
            WarningMessages.Add(message);
        }
    }

    private static TimberbornFireSystem CreateInitializedFireSystem(
        RecordingFireSimulator simulator,
        params TimberbornCellSource[] sources)
    {
        TimberbornFireSystem fireSystem = new(new RecordingFireSimulatorFactory(simulator));
        fireSystem.Initialize(new FireGrid(simulator.Width, simulator.Height, simulator.Depth), sources);
        simulator.RegisteredChanges.Clear();
        return fireSystem;
    }

    private static TimberbornCellSource CreateBurnDurationSource(int x, int y, int z, byte fuel)
    {
        return new TimberbornResourceAdapter().CreateSource(
            x,
            y,
            z,
            fuel,
            flammability: 3,
            TimberbornResourceKind.Vegetation,
            WildfireMaterialClass.Tree,
            materialTargetId: (uint)fuel);
    }

    private static TimberbornBurnDamageTargetState CreateBurnDamageState(
        string stableId,
        string specId,
        TimberbornBurnDamageTargetKind targetKind,
        byte fuelValue,
        byte flammability,
        int damageCapacity,
        int damageTaken,
        IReadOnlyList<int> ownedCellIndices)
    {
        return new TimberbornBurnDamageTargetState(
            new TimberbornBurnDamageTargetKey(stableId),
            specId,
            targetKind,
            TimberbornBurnMaterialKind.Constructed,
            damageCapacity,
            fuelValue,
            flammability,
            damageTaken,
            LastDamagedTick: 0,
            OwnedCellIndices: ownedCellIndices.ToArray(),
            MissingResourceIds: [],
            AccountedResourceIds: ["Log"]);
    }

    private static TimberbornBurnDamageTargetState CreateOrganicBurnDamageState(
        string stableId,
        string specId,
        TimberbornBurnDamageTargetKind targetKind,
        IReadOnlyList<int> ownedCellIndices,
        IReadOnlyList<string> accountedResourceIds)
    {
        return new TimberbornBurnDamageTargetState(
            new TimberbornBurnDamageTargetKey(stableId),
            specId,
            targetKind,
            TimberbornBurnMaterialKind.Organic,
            DamageCapacity: 2,
            FuelValue: 1,
            Flammability: 3,
            DamageTaken: 0,
            LastDamagedTick: 0,
            ownedCellIndices,
            MissingResourceIds: [],
            accountedResourceIds);
    }

    private sealed class RecordingFireSimulatorFactory(RecordingFireSimulator simulator) : ITimberbornFireSimulatorFactory
    {
        public IGpuFireSimulator Create(
            FireGrid grid,
            ReadOnlySpan<ushort> initialCells,
            ReadOnlySpan<WildfireMaterialField> materialFields)
        {
            Assert.Equal(simulator.Width, grid.Width);
            Assert.Equal(simulator.Height, grid.Height);
            Assert.Equal(simulator.Depth, grid.Depth);
            return simulator;
        }
    }

    private sealed class RecordingFireSimulator(int width, int height, int depth) :
        IGpuFireSimulator,
        ITimberbornConfigurableFireSimParameters
    {
        public int Width { get; } = width;

        public int Height { get; } = height;

        public int Depth { get; } = depth;

        public List<FireSimChange> RegisteredChanges { get; } = [];

        public Queue<GpuFireStepResult> TickResults { get; } = [];

        public int TickCallCount { get; private set; }

        public bool FailNextTick { get; set; }

        public FireSimParameters Parameters { get; private set; } = FireSimParameters.Default;

        public void RegisterChange(FireSimChange change)
        {
            RegisteredChanges.Add(change);
        }

        public GpuFireStepResult Tick()
        {
            if (FailNextTick)
            {
                FailNextTick = false;
                throw new InvalidOperationException("Simulated dispatch failure.");
            }
            TickCallCount++;
            return TickResults.Count > 0
                ? TickResults.Dequeue()
                : new GpuFireStepResult([], Tick: (uint)TickCallCount);
        }

        public void UpdateParameters(FireSimParameters parameters)
        {
            Parameters = parameters;
        }

        public IDisposable Subscribe(IFireSimListener listener)
        {
            return NullDisposable.Instance;
        }
    }

    private sealed class NullDisposable : IDisposable
    {
        public static readonly NullDisposable Instance = new();

        private NullDisposable()
        {
        }

        public void Dispose()
        {
        }
    }
}
