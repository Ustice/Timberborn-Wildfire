using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Fact]
    public void ADepletionOnTheDeadlineWinsOverTimeoutAndHeatAccountingContinues()
    {
        var simulator = new RecordingFireSimulator(width: 4, height: 6, depth: 2);
        using var fire = CreateInitializedFireSystem(simulator, CreateBurnDurationSource(1, 3, 1, 4));
        ushort lit = PackedCell.Pack(fuel: 4, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 1);
        ushort spent = PackedCell.Pack(fuel: 0, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 0);
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(36, lit, spent)], Tick: 2));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, spent, lit)], Tick: 10));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, lit, spent)], Tick: 74));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, spent, lit)], Tick: 75));

        fire.Qa.QueueBurnDurationQaStimulus("low");
        fire.Tick();
        Assert.Equal("queued", fire.Qa.BurnDurationProofState.Status);
        fire.Tick();
        fire.Tick();
        var result = fire.Qa.BurnDurationProofState;
        Assert.Equal("depleted", result.Status);
        Assert.False(result.TimedOut);
        Assert.Equal(65u, result.ElapsedBurnTicks);
        Assert.Equal(74u, result.DepletionTick);

        fire.Tick();
        Assert.Equal(result with { SustainedHeatAppliedTicks = 4 }, fire.Qa.BurnDurationProofState);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothIgnitionCommandsFavorNearbyCellsAndBreakTiesByCellIndex(bool forceBurn)
    {
        var simulator = new RecordingFireSimulator(width: 7, height: 1, depth: 3);
        var trees = new TimberbornResourceAdapter();
        var soil = new TimberbornTerrainAdapter();
        using var fire = CreateInitializedFireSystem(simulator,
            soil.CreateSource(3, 0, 0, isSolid: true, soilContamination: 7),
            trees.CreateTreeSource(6, 0, 0, materialTargetId: 1),
            trees.CreateTreeSource(5, 0, 0, materialTargetId: 2),
            trees.CreateTreeSource(4, 0, 0, materialTargetId: 3),
            trees.CreateTreeSource(3, 0, 0, materialTargetId: 4),
            trees.CreateTreeSource(2, 0, 0, materialTargetId: 5),
            trees.CreateTreeSource(3, 0, 1, materialTargetId: 6),
            trees.CreateTreeSource(3, 0, 2, materialTargetId: 7));

        if (forceBurn) fire.Qa.QueueQaDeltaStimulus(TimberbornQaFieldTargetSelectors.ContaminatedTree);
        else fire.Qa.QueueQaSelectedTreeDeltaStimulus(new RecordingSelectedTreeTargetProvider(3));

        int[] expected = forceBurn ? [3, 2, 4, 10] : [3, 2, 4, 10, 5];
        Assert.Equal(expected, simulator.RegisteredChanges.Select(change => change.CellIndex));
        Assert.All(simulator.RegisteredChanges, change =>
        {
            Assert.Equal((byte)15, change.SetHeat);
            Assert.Equal(forceBurn ? (byte?)7 : null, change.SetBurningLevel);
            Assert.Equal(forceBurn, change.SetFuel.HasValue);
            Assert.Equal(forceBurn, change.SetWater.HasValue);
        });
    }

    [Fact]
    public void QueueQaSelectedTreeDeltaStimulusRegistersSelectedImportedTreeHeatChange()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(1, 1, 0, materialTargetId: 11u),
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaSelectedTreeDeltaStimulus(
            new RecordingSelectedTreeTargetProvider(38));

        Assert.Equal(TimberbornQaFieldTargetSelectors.SelectedTree, result.TargetSelector);
        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Contains(simulator.RegisteredChanges, static change => change.CellIndex == 38);
        Assert.All(simulator.RegisteredChanges, static change =>
        {
            Assert.Equal((byte)15, change.SetHeat);
            Assert.Null(change.SetFuel);
            Assert.Null(change.SetFlammability);
            Assert.Null(change.SetBurningLevel);
            Assert.Null(change.SetTerrain);
            Assert.Null(change.SetWater);
        });
        Assert.Equal(simulator.RegisteredChanges.Count, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaSelectedTreeDeltaStimulusPegsHeatAcrossIgnitionBuildupTicks()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        fireSystem.Qa.QueueQaSelectedTreeDeltaStimulus(new RecordingSelectedTreeTargetProvider(38));

        Assert.Single(simulator.RegisteredChanges);

        fireSystem.Tick();
        Assert.Single(simulator.RegisteredChanges);

        Enumerable.Range(0, 11).ToList().ForEach(_ => fireSystem.Tick());
        Assert.Equal(12, simulator.RegisteredChanges.Count);

        fireSystem.Tick();
        Assert.Equal(12, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, static change =>
        {
            Assert.Equal(38, change.CellIndex);
            Assert.Equal((byte)15, change.SetHeat);
        });
    }

    [Fact]
    public void QueueQaSelectedTreeDeltaStimulusUsesExplicitIgnitionDuration()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));
        Assert.True(fireSystem.TryApplyPreset(new TimberbornFireSimParameterPreset(
            "custom-duration", FireSimParameters.Default, SustainedIgnitionDispatchTicks: 72)));

        fireSystem.Qa.QueueQaSelectedTreeDeltaStimulus(new RecordingSelectedTreeTargetProvider(38));

        Enumerable.Range(0, 72).ToList().ForEach(_ => fireSystem.Tick());
        Assert.Equal(72, simulator.RegisteredChanges.Count);

        fireSystem.Tick();
        Assert.Equal(72, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, static change =>
        {
            Assert.Equal(38, change.CellIndex);
            Assert.Equal((byte)15, change.SetHeat);
        });
    }

    [Fact]
    public void DisabledQaDeltaStimulusFailsWithoutQueuingExternalChange()
    {
        TimberbornQaCommandState state = new(
            IsSimulatorIntegrated: true,
            IsGameContextRuntimeLoaded: true,
            WildfireEnabled: false,
            Width: 8,
            Height: 6,
            Depth: 4,
            TickCount: 12,
            QueuedChangeCount: 0,
            LastDeltaCount: 0);
        RecordingStateProvider stateProvider = new(state);
        RecordingDeltaStimulus deltaStimulus = new(
            new TimberbornQaDeltaStimulusResult(TimberbornQaFieldTargetSelectors.Default, 91, 3, 4, 2, WildfireMaterialClass.Tree, 77u, 498, 15, 1));
        RecordingLogSink logSink = new();
        TimberbornQaCommandBridge bridge = new(stateProvider, deltaStimulus, logSink, access: TimberbornQaCommandAccess.Development);

        TimberbornQaCommandResult result = bridge.Execute("qa-delta-stimulus");

        Assert.False(result.Success);
        Assert.Equal("failure", result.Status);
        Assert.Equal("wildfire_disabled", result.Message);
        Assert.Equal(0, deltaStimulus.CallCount);
        Assert.Equal(1, stateProvider.CallCount);
        Assert.Contains("wildfire_enabled=false", result.ResultToken);
        Assert.Contains("loaded_game_ready=false", result.ResultToken);
        Assert.Contains(result.ResultToken, logSink.WarningMessages);
    }

    [Theory]
    [InlineData("low", 37, 1, 3, 1, 4)]
    [InlineData("medium", 38, 2, 3, 1, 9)]
    [InlineData("high", 39, 3, 3, 1, 15)]
    public void QueueBurnDurationQaStimulusSchedulesSustainedNamedBoundHeatChanges(
        string target,
        int expectedCellIndex,
        int expectedX,
        int expectedY,
        int expectedZ,
        byte expectedFuel)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4),
            CreateBurnDurationSource(2, 3, 1, 9),
            CreateBurnDurationSource(3, 3, 1, 15));

        TimberbornQaBurnDurationStimulusResult result =
            fireSystem.Qa.QueueBurnDurationQaStimulus(target);

        Assert.Equal(expectedCellIndex, result.CellIndex);
        Assert.Equal(expectedX, result.X);
        Assert.Equal(expectedY, result.Y);
        Assert.Equal(expectedZ, result.Z);
        Assert.Equal(expectedFuel, result.InitialFuel);
        Assert.Equal((byte)15, result.SetHeat);
        Assert.Equal(12, result.SustainedHeatTicks);
        Assert.Equal(12, result.QueuedHeatChangeCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(expectedCellIndex, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Null(change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
        Assert.Equal(target, fireSystem.Qa.BurnDurationProofState.Target);
        Assert.Equal(expectedFuel, fireSystem.Qa.BurnDurationProofState.InitialFuel);
        Assert.Equal(12, fireSystem.Qa.BurnDurationProofState.SustainedHeatTicks);
        Assert.Equal(0, fireSystem.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.False(fireSystem.Qa.BurnDurationProofState.SustainedHeatComplete);
        Assert.Equal("queued", fireSystem.Qa.BurnDurationProofState.Status);
    }

    [Fact]
    public void BurnDurationQaStimulusPegsMaxHeatForTwelveSuccessfulDispatches()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));

        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        Enumerable.Range(0, 12)
            .ToList()
            .ForEach(_ => fireSystem.Tick());

        Assert.Equal(12, simulator.RegisteredChanges.Count);
        simulator.RegisteredChanges
            .ForEach(change =>
            {
                Assert.Equal(37, change.CellIndex);
                Assert.Equal((byte)15, change.SetHeat);
                Assert.Null(change.SetFuel);
                Assert.Null(change.SetWater);
            });
        Assert.Equal(12, fireSystem.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.True(fireSystem.Qa.BurnDurationProofState.SustainedHeatComplete);
    }

    [Fact]
    public void BurnDurationQaProofRecordsStartDepletionAndElapsedTicksFromSimulatorDeltas()
    {
        ushort coldCell = PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 0, terrain: 1, burningLevel: 0);
        ushort burningFuel4 = PackedCell.Pack(fuel: 4, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 1);
        ushort burningFuel3 = PackedCell.Pack(fuel: 3, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 1);
        ushort depletedCell = PackedCell.Pack(fuel: 0, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 0);
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, coldCell, burningFuel4)], Tick: 5));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, burningFuel4, burningFuel3)], Tick: 6));
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(37, burningFuel3, depletedCell)], Tick: 7));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));

        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        fireSystem.Tick();
        fireSystem.Tick();
        fireSystem.Tick();

        TimberbornQaBurnDurationProofState proof = fireSystem.Qa.BurnDurationProofState;
        Assert.Equal("low", proof.Target);
        Assert.Equal(37, proof.CellIndex);
        Assert.Equal(4, proof.InitialFuel);
        Assert.Equal(5u, proof.BurnStartTick);
        Assert.Equal(7u, proof.DepletionTick);
        Assert.Equal(3u, proof.ElapsedBurnTicks);
        Assert.False(proof.TimedOut);
        Assert.Equal("depleted", proof.Status);
    }

    [Fact]
    public void BurnDurationQaProofRecordsLowFuelDepletionBehindSustainedHeatDelta()
    {
        ushort lowFuelWetCrop = PackedCell.Pack(fuel: 4, heat: 12, flammability: 2, water: 1, terrain: 1, burningLevel: 0);
        ushort heatPeggedLowFuelCrop = PackedCell.SetBurningLevel(PackedCell.SetHeat(lowFuelWetCrop, 15), 1);
        ushort depletedCrop = PackedCell.Pack(fuel: 0, heat: 11, flammability: 2, water: 0, terrain: 1, burningLevel: 0);
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        simulator.TickResults.Enqueue(new GpuFireStepResult(
            [
                new CellDelta(37, lowFuelWetCrop, heatPeggedLowFuelCrop),
                new CellDelta(37, heatPeggedLowFuelCrop, depletedCrop),
            ],
            Tick: 33));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));

        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        fireSystem.Tick();

        TimberbornQaBurnDurationProofState proof = fireSystem.Qa.BurnDurationProofState;
        Assert.Equal("low", proof.Target);
        Assert.Equal(37, proof.CellIndex);
        Assert.Equal(33u, proof.BurnStartTick);
        Assert.Equal(33u, proof.DepletionTick);
        Assert.Equal(1u, proof.ElapsedBurnTicks);
        Assert.False(proof.TimedOut);
        Assert.Equal("depleted", proof.Status);
    }

    [Fact]
    public void BurnDurationQaProofRecordsLowFuelDepletionBeforeSustainedHeatDelta()
    {
        ushort lowFuelWetCrop = PackedCell.Pack(fuel: 4, heat: 12, flammability: 2, water: 1, terrain: 1, burningLevel: 0);
        ushort heatPeggedLowFuelCrop = PackedCell.SetBurningLevel(PackedCell.SetHeat(lowFuelWetCrop, 15), 1);
        ushort depletedCrop = PackedCell.Pack(fuel: 0, heat: 11, flammability: 2, water: 0, terrain: 1, burningLevel: 0);
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        simulator.TickResults.Enqueue(new GpuFireStepResult(
            [
                new CellDelta(37, heatPeggedLowFuelCrop, depletedCrop),
                new CellDelta(37, lowFuelWetCrop, heatPeggedLowFuelCrop),
            ],
            Tick: 33));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(1, 3, 1, 4));

        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        fireSystem.Tick();

        TimberbornQaBurnDurationProofState proof = fireSystem.Qa.BurnDurationProofState;
        Assert.Equal("low", proof.Target);
        Assert.Equal(37, proof.CellIndex);
        Assert.Equal(33u, proof.BurnStartTick);
        Assert.Equal(33u, proof.DepletionTick);
        Assert.Equal(1u, proof.ElapsedBurnTicks);
        Assert.False(proof.TimedOut);
        Assert.Equal("depleted", proof.Status);
    }

    [Fact]
    public void BurnDurationQaProofReportsTimeoutWhenTargetDoesNotDeplete()
    {
        ushort coldCell = PackedCell.Pack(fuel: 0, heat: 0, flammability: 0, water: 0, terrain: 1, burningLevel: 0);
        ushort burningFuel9 = PackedCell.Pack(fuel: 9, heat: 15, flammability: 3, water: 0, terrain: 1, burningLevel: 1);
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        simulator.TickResults.Enqueue(new GpuFireStepResult([new CellDelta(38, coldCell, burningFuel9)], Tick: 10));
        simulator.TickResults.Enqueue(new GpuFireStepResult([], Tick: 74));
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            CreateBurnDurationSource(2, 3, 1, 9));

        fireSystem.Qa.QueueBurnDurationQaStimulus("medium");
        fireSystem.Tick();
        fireSystem.Tick();

        TimberbornQaBurnDurationProofState proof = fireSystem.Qa.BurnDurationProofState;
        Assert.Equal("medium", proof.Target);
        Assert.Equal(10u, proof.BurnStartTick);
        Assert.Null(proof.DepletionTick);
        Assert.Equal(65u, proof.ElapsedBurnTicks);
        Assert.True(proof.TimedOut);
        Assert.Equal("no_depletion_timeout", proof.Status);
    }

    [Fact]
    public void FireSimParameterPresetsExposeExpectedNamedProfiles()
    {
        string[] names = TimberbornFireSimParameterPresets.All
            .Select(static preset => preset.Name)
            .ToArray();

        Assert.Equal(["default", "natural-ignition-test", "slow-reactable", "harsh", "wildfire", "conservative", "high-threshold-high-bonus"], names);
        Assert.True(TimberbornFireSimParameterPresets.TryGet("slow-reactable", out TimberbornFireSimParameterPreset? preset));
        Assert.Equal(5u, preset.Parameters.IgnitionPoint);
        Assert.Equal(1u, preset.Parameters.FireFuelBurnDownPressureNumerator);
        Assert.Equal(2u, preset.Parameters.FireFuelBurnDownPressureDenominator);
        Assert.Equal(96, preset.SustainedIgnitionDispatchTicks);
        Assert.True(TimberbornFireSimParameterPresets.TryGet("high-threshold-high-bonus", out TimberbornFireSimParameterPreset? highPreset));
        Assert.Equal(5u, highPreset.Parameters.IgnitionPoint);
        Assert.Equal(6u, highPreset.Parameters.FireFuelHeatWeight);
        Assert.Equal(0u, highPreset.Parameters.FireWaterIgnitionPenalty);
        Assert.Equal(2u, highPreset.Parameters.FireFuelBurnDownPressureNumerator);
        Assert.Equal(1u, highPreset.Parameters.FireFuelBurnDownPressureDenominator);
        Assert.True(TimberbornFireSimParameterPresets.TryGet("natural-ignition-test", out var ignitionTest));
        Assert.Equal(NaturalIgnitionParameters.Test, ignitionTest.NaturalIgnition);
        Assert.Equal(NaturalIgnitionParameters.Default, TimberbornFireSimParameterPresets.Default.NaturalIgnition);
        Assert.False(TimberbornFireSimParameterPresets.TryGet("IgnitionPoint=1", out _));
    }

    [Fact]
    public void FireSimPresetStateRejectsUnknownNamesAndKeepsCurrentPreset()
    {
        TimberbornFireSimParameterPresetState state = new();

        var selected = state.Select(" HARSH ");
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => state.Select("raw=1"));

        Assert.Equal("harsh", selected.Name);
        Assert.Same(selected, state.CurrentPreset);
        Assert.Contains("Known presets", exception.Message);
    }

    [Fact]
    public void ReinitializationClearsQaProofAndPendingStimuli()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornCellSource source = CreateBurnDurationSource(1, 3, 1, 4);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator, source);
        Assert.Null(fireSystem.ActiveQa);
        var controller = fireSystem.Qa;
        controller.QueueBurnDurationQaStimulus("low");
        fireSystem.Tick();
        Assert.Equal(1, controller.BurnDurationProofState.SustainedHeatAppliedTicks);

        fireSystem.Initialize(new FireGrid(4, 6, 2), new[] { source });
        simulator.RegisteredChanges.Clear();
        fireSystem.Tick();

        Assert.Empty(simulator.RegisteredChanges);
        Assert.Same(controller, fireSystem.ActiveQa);
        Assert.Equal("placeholder", controller.BurnDurationProofState.Status);
        Assert.Null(controller.QaDeltaStimulusSustainedHeatState);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void FinalHeatCountsOnlyAfterSuccessfulRetryEvenWhenNoRepeatsRemain(int duration)
    {
        var simulator = new RecordingFireSimulator(4, 6, 2);
        using var fire = CreateInitializedFireSystem(simulator, CreateBurnDurationSource(1, 3, 1, 4));
        Assert.True(fire.TryApplyPreset(new TimberbornFireSimParameterPreset(
            "short", FireSimParameters.Default, SustainedIgnitionDispatchTicks: duration)));
        fire.Qa.QueueBurnDurationQaStimulus("low");
        for (int i = 1; i < duration; i++) fire.Tick();

        simulator.FailNextTick = true;
        Assert.Throws<InvalidOperationException>(() => fire.Tick());
        Assert.Equal(duration - 1, fire.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.False(fire.Qa.BurnDurationProofState.SustainedHeatComplete);

        fire.Tick();
        Assert.Equal(duration, fire.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.True(fire.Qa.BurnDurationProofState.SustainedHeatComplete);
        fire.Tick();
        Assert.Equal(duration, simulator.RegisteredChanges.Count);
    }

    [Fact]
    public void ReplacementIgnitionWithTheSameLogLabelCannotCompleteABurnTrial()
    {
        var simulator = new RecordingFireSimulator(4, 6, 2);
        using var fire = CreateInitializedFireSystem(simulator, CreateBurnDurationSource(1, 3, 1, 4));
        fire.Qa.QueueBurnDurationQaStimulus("low");
        fire.Tick();

        FireSimChange other = new(38, SetHeat: 15);
        int duration = fire.RegisterSustainedIgnitionChanges([other], "qa_burn_duration_stimulus");
        for (int i = 0; i < duration; i++) fire.Tick();

        Assert.Equal(duration + 1, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges.Skip(1), change => Assert.Equal(other, change));
        Assert.Equal(1, fire.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.False(fire.Qa.BurnDurationProofState.SustainedHeatComplete);
    }

    [Fact]
    public void RepeatedHeatPrecedesExposureAndNeitherTrialAdvancesOnRetry()
    {
        var simulator = new RecordingFireSimulator(4, 6, 2);
        using var fire = CreateInitializedFireSystem(simulator, CreateBurnDurationSource(1, 3, 1, 4));
        var qa = fire.Qa;
        qa.QueueBurnDurationQaStimulus("low");
        qa.QueueQaDeltaStimulus("toxic-beaver-exposure", beaverExposureTarget:
            TimberbornBeaverFieldExposureQaTarget.Available(fire.RequireInitializedGrid(),
                new BeaverNeighborhood(new("beaver-1", 2, 3, 1), [38]), sampledBeaverCount: 1));
        fire.Tick();
        var heat = simulator.RegisteredChanges[0];
        var smoke = simulator.RegisteredChanges[1];
        Assert.Equal(37, heat.CellIndex);
        Assert.Equal(38, smoke.CellIndex);
        Assert.True(smoke.SetSmoke > 0);

        simulator.FailNextTick = true;
        Assert.Throws<InvalidOperationException>(() => fire.Tick());
        Assert.Equal([heat, smoke, heat, smoke], simulator.RegisteredChanges);
        Assert.Equal(1, qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.Equal(1, qa.QaDeltaStimulusSustainedHeatState!.CompletedCycleCount);

        fire.Tick();
        Assert.Equal([heat, smoke, heat, smoke], simulator.RegisteredChanges);
        Assert.Equal(2, qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.Equal(2, qa.QaDeltaStimulusSustainedHeatState.CompletedCycleCount);

        // A native input defers the heat repeat but the exposure still advances.
        FireSimChange water = new(3, SetWater: 3);
        fire.PrepareNativeInputs = () => fire.RegisterChange(water);
        fire.Tick();
        Assert.Equal([water, smoke], simulator.RegisteredChanges.Skip(4));
        Assert.Equal(2, qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.Equal(3, qa.QaDeltaStimulusSustainedHeatState.CompletedCycleCount);
    }

    [Fact]
    public void FailedDispatchDoesNotAdvanceQaProofOrDuplicateQueuedHeat()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator, CreateBurnDurationSource(1, 3, 1, 4));
        fireSystem.Qa.QueueBurnDurationQaStimulus("low");
        simulator.FailNextTick = true;

        Assert.Throws<InvalidOperationException>(() => fireSystem.Tick());
        Assert.Equal(0, fireSystem.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.Single(simulator.RegisteredChanges);

        fireSystem.Tick();

        Assert.Equal(1, fireSystem.Qa.BurnDurationProofState.SustainedHeatAppliedTicks);
        Assert.Single(simulator.RegisteredChanges);
    }

    [Theory]
    [InlineData("default", 12)]
    [InlineData("slow-reactable", 96)]
    public void UserIgnitionYieldsToExternalInputsAndStillCompletesItsDuration(string presetName, int expectedDuration)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        Assert.True(TimberbornFireSimParameterPresets.TryGet(presetName, out TimberbornFireSimParameterPreset preset));
        Assert.True(fireSystem.TryApplyPreset(preset));
        FireSimChange ignition = new(1, SetHeat: 15);
        var batch = new[] { ignition };
        int duration = fireSystem.RegisterSustainedIgnitionChanges(batch, "burn_tool");
        batch[0] = new(3, SetHeat: 8); // The caller can reuse its buffer during the burn.
        fireSystem.Tick();
        fireSystem.RegisterChange(new FireSimChange(2, SetWater: 3));
        fireSystem.Tick();
        Assert.Single(simulator.RegisteredChanges, change => change == ignition);

        for (int tick = 1; tick < duration; tick++)
        {
            fireSystem.Tick();
        }
        fireSystem.Tick();

        Assert.Equal(expectedDuration, duration);
        Assert.Equal(duration, simulator.RegisteredChanges.Count(change => change == ignition));
        Assert.Null(fireSystem.ActiveQa);
        Assert.Equal("placeholder", fireSystem.Qa.BurnDurationProofState.Status);
    }
}
