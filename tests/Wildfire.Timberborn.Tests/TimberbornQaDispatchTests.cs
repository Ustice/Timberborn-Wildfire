using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Fact]
    public void ExecuteQaFirePresetSelectsNamedPresetWithoutRawParameters()
    {
        RecordingFireSimParameterPresetSelector selector = new();
        RecordingStateProvider stateProvider = new(
            new TimberbornQaCommandState(IsSimulatorIntegrated: true, WildfireEnabled: true));
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            selector,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-fire-preset slow-reactable");

        Assert.True(result.Success);
        Assert.Equal("qa-fire-preset", result.Command);
        Assert.Equal(["help", "qa-fire-preset", "qa-readiness", "status"], result.KnownCommands);
        Assert.Equal(["slow-reactable"], selector.PresetNames);
        Assert.Contains("selected_fire_sim_preset_name=slow-reactable", result.Message);
        Assert.Contains("ignition=5", result.Message);
        Assert.Equal(2, stateProvider.CallCount);
    }

    [Fact]
    public void ExecuteQaFirePresetRejectsInvalidNamesBeforeSelectorRuns()
    {
        RecordingFireSimParameterPresetSelector selector = new();
        RecordingStateProvider stateProvider = new(TimberbornQaCommandState.Placeholder);
        TimberbornQaCommandBridge bridge = new(
            stateProvider,
            NullTimberbornQaDeltaStimulus.Instance,
            NullTimberbornQaBuildingBurnoutStimulus.Instance,
            NullTimberbornQaWaterSuppressionStimulus.Instance,
            NullTimberbornQaBurnDurationStimulus.Instance,
            selector,
            new RecordingLogSink(),
            access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-fire-preset IgnitionPoint=1");

        Assert.False(result.Success);
        Assert.Equal("failure", result.Status);
        Assert.Contains("does not accept arguments", result.Message);
        Assert.Empty(selector.PresetNames);
        Assert.Equal(0, stateProvider.CallCount);
    }

    [Fact]
    public void QueueBuildingBurnoutQaStimulusRegistersOnlyTargetedFieldChanges()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));
        RecordingBuildingBurnoutTargetProvider targetProvider = new(
            new TimberbornQaBuildingBurnoutStimulusTarget(38, 2, 3, 1, 39));

        TimberbornQaBuildingBurnoutStimulusResult result =
            fireSystem.Qa.QueueBuildingBurnoutQaStimulus(targetProvider);

        Assert.Equal(new TimberbornQaBuildingBurnoutStimulusResult(38, 2, 3, 1, 39, 15, 0, 2), result);
        Assert.Equal(1, targetProvider.CallCount);
        Assert.Equal([new FireGrid(4, 6, 2)], targetProvider.Grids);
        Assert.Equal(2, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, change =>
        {
            Assert.Equal(38, change.CellIndex);
            Assert.Null(change.AddHeat);
            Assert.Null(change.AddFuel);
            Assert.Null(change.SetWater);
            Assert.Null(change.SetFlammability);
            Assert.Null(change.SetBurningLevel);
            Assert.Null(change.SetTerrain);
            Assert.Null(change.SetCell);
        });
        Assert.Equal((byte)15, simulator.RegisteredChanges[0].SetHeat);
        Assert.Equal((byte)0, simulator.RegisteredChanges[1].SetFuel);
        Assert.Equal(2, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueWaterSuppressionQaStimulusRegistersExactlyOneBoundSetWaterChange()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaWaterSuppressionStimulusResult result =
            fireSystem.Qa.QueueWaterSuppressionQaStimulus();

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal((byte)3, result.SetWater);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Equal((byte)3, change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Null(change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Theory]
    [InlineData("clean", 0, 0, false)]
    [InlineData("tainted", 7, 1, true)]
    public void QueueAshWaterQaStimulusRegistersBoundAshAndWaterOnOneImportedTarget(
        string target,
        byte ashContamination,
        int expectedWaterTaintAttempts,
        bool expectedWaterTaint)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaAshWaterStimulusResult result = fireSystem.Qa.QueueAshWaterQaStimulus(target);

        Assert.Equal(target, result.Target);
        Assert.Equal(target, result.AshQuality);
        Assert.Equal(38, result.CellIndex);
        Assert.Equal(2, result.X);
        Assert.Equal(3, result.Y);
        Assert.Equal(1, result.Z);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal((byte)3, result.SetAsh);
        Assert.Equal(ashContamination, result.SetAshContamination);
        Assert.Equal((byte)3, result.SetWater);
        Assert.Equal(1, result.QueuedAshChangeCount);
        Assert.Equal(1, result.QueuedWaterChangeCount);
        Assert.Equal(expectedWaterTaintAttempts, result.ExpectedWaterTaintAttemptCount);
        Assert.Equal(expectedWaterTaint, result.ExpectedWaterTaint);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Equal((byte)3, change.SetAsh);
        Assert.Equal(ashContamination, change.SetAshContamination);
        Assert.Equal((byte)3, change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Null(change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueWaterSuppressionQaStimulusTargetsContaminatedTreeWithoutDecontamination()
    {
        RecordingFireSimulator simulator = new(width: 2, height: 1, depth: 1);
        TimberbornTerrainAdapter terrainAdapter = new();
        TimberbornResourceAdapter resourceAdapter = new();
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            terrainAdapter.CreateSource(0, 0, 0, isSolid: true),
            resourceAdapter.CreateTreeSource(0, 0, 0, materialTargetId: 1u),
            terrainAdapter.CreateSource(1, 0, 0, isSolid: true, soilContamination: 7),
            resourceAdapter.CreateTreeSource(1, 0, 0, materialTargetId: 2u));

        TimberbornQaWaterSuppressionStimulusResult result =
            fireSystem.Qa.QueueWaterSuppressionQaStimulus(TimberbornQaFieldTargetSelectors.ContaminatedTree);

        Assert.Equal(1, result.CellIndex);
        Assert.Equal((byte)7, result.TargetSoilContamination);
        Assert.True(result.IsAffectedCellContaminated);
        Assert.False(result.IsContaminatedSuppressionInput);
        Assert.False(result.IsBadwaterSuppressionInput);
        Assert.Equal(1, fireSystem.ContaminationFireSummary.ContaminatedAffectedMapCellCount);
        Assert.Equal(0, fireSystem.ContaminationFireSummary.ContaminatedWaterSuppressionInputCellCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(1, change.CellIndex);
        Assert.Equal((byte)3, change.SetWater);
    }

    [Fact]
    public void WaterSuppressionQaStimulusAppliesOnNextCadenceDispatchTick()
    {
        ushort burningCell = PackedCell.Pack(fuel: 15, heat: 15, flammability: 1, water: 0, terrain: 1, burningLevel: 1);
        ushort wetCell = PackedCell.SetWater(burningCell, 3);
        RecordingFireSimulator simulator = new(width: 1, height: 1, depth: 1);
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(0, burningCell, wetCell)], Tick: 1));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(0, 0, 0, materialTargetId: 77u));
        TimberbornFixedCadenceFireDispatcher dispatcher = new(
            fireSystem,
            TimberbornFireCadence.FromSeconds(1),
            NullTimberbornFireLogSink.Instance);

        fireSystem.Qa.QueueWaterSuppressionQaStimulus();
        TimberbornFireDispatchResult waiting = dispatcher.Update(
            new TimberbornFireUpdate(1, TimeSpan.FromMilliseconds(500)));

        Assert.False(waiting.DidDispatch);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(0, simulator.TickCallCount);
        Assert.Equal(0u, fireSystem.LastTick);
        Assert.Equal(0, fireSystem.LastDeltaCount);

        TimberbornFireDispatchResult dispatched = dispatcher.Update(
            new TimberbornFireUpdate(2, TimeSpan.FromMilliseconds(500)));

        Assert.True(dispatched.DidDispatch);
        Assert.Equal(1, simulator.TickCallCount);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(1u, fireSystem.LastTick);
        Assert.Equal(1, fireSystem.LastDeltaCount);
        Assert.True(dispatched.Step.HasValue);
        Assert.Equal([new CellDelta(0, burningCell, wetCell)], dispatched.Step.Value.Deltas);
    }

    [Fact]
    public void DisabledDispatcherSkipsTicksAndDoesNotAccumulateCatchUpElapsed()
    {
        RecordingFireSimulator simulator = new(width: 1, height: 1, depth: 1);
        RecordingFireLogSink logSink = new();
        bool isEnabled = false;
        TimberbornFireSystem fireSystem = new(
            simulator,
            new TimberbornFireCellMapper(),
            logSink);
        TimberbornFixedCadenceFireDispatcher dispatcher = new(
            fireSystem,
            TimberbornFireCadence.FromSeconds(1),
            logSink,
            () => isEnabled);

        TimberbornFireDispatchResult disabled = dispatcher.Update(
            new TimberbornFireUpdate(1, TimeSpan.FromSeconds(5)));
        isEnabled = true;
        TimberbornFireDispatchResult waiting = dispatcher.Update(
            new TimberbornFireUpdate(2, TimeSpan.FromMilliseconds(500)));

        Assert.False(disabled.DidDispatch);
        Assert.Equal("wildfire-disabled", disabled.Reason);
        Assert.False(waiting.DidDispatch);
        Assert.Equal("cadence-not-reached", waiting.Reason);
        Assert.Equal(0, simulator.TickCallCount);
        Assert.Contains(
            "wildfire_timberborn_dispatch_skipped_disabled game_update_id=1",
            logSink.InfoMessages);
    }

    [Fact]
    public void TimberbornRuntimeAutoDispatchGuardDisablesLargeLiveMaps()
    {
        FireGrid largeValidationMap = new(256, 256, 23);

        Assert.True(TimberbornAutoDispatchPolicy.IsAllowedCellCount(largeValidationMap.CellCount));
        Assert.True(TimberbornAutoDispatchPolicy.IsAllowedCellCount(TimberbornAutoDispatchPolicy.CellLimit));
        Assert.False(TimberbornAutoDispatchPolicy.IsAllowedCellCount(TimberbornAutoDispatchPolicy.CellLimit + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TimberbornAutoDispatchPolicy.IsAllowedCellCount(-1));
    }

    [Fact]
    public void FindBuildingBurnoutQaTargetSkipsUnusableCellsAndReportsScannedCount()
    {
        FireGrid grid = new(4, 3, 2);

        TimberbornQaBuildingBurnoutStimulusTarget result =
            TimberbornQaBuildingBurnoutStimulusTargets.FindFirstUsableTarget(
                grid,
                cell => cell == (1, 0, 1) || cell == (2, 0, 1));

        Assert.Equal(new TimberbornQaBuildingBurnoutStimulusTarget(13, 1, 0, 1, 14), result);
    }

    [Fact]
    public void FindBuildingBurnoutQaTargetThrowsWhenNoUsableCellExists()
    {
        FireGrid grid = new(2, 2, 1);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            TimberbornQaBuildingBurnoutStimulusTargets.FindFirstUsableTarget(
                grid,
                static _ => false));

        Assert.Contains("No unpaused pausable Timberborn building cell", exception.Message);
    }
}
