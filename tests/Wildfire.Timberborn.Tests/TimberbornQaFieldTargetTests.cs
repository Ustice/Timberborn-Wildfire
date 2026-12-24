using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Fact]
    public void QueueQaDeltaStimulusRegistersExactlyOneImportedTargetIgnitionChange()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus();

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal((byte)15, result.SetHeat);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, change.CellIndex);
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
    }

    [Fact]
    public void QueueQaDeltaStimulusTaintedAshQueuesSimulatorAshContaminationOnly()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornResourceAdapter().CreateTreeSource(2, 3, 1, materialTargetId: 77u));

        TimberbornQaDeltaStimulusResult result =
            fireSystem.Qa.QueueQaDeltaStimulus(TimberbornQaFieldTargetSelectors.TaintedAsh);

        Assert.Equal(TimberbornQaFieldTargetSelectors.TaintedAsh, result.TargetSelector);
        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Tree, result.MaterialClass);
        Assert.Equal("qa_tainted_ash_field", result.TargetSource);
        Assert.Equal(0, result.SetHeat);
        Assert.Equal(0, result.QueuedHeatChangeCount);
        Assert.Equal((byte)3, result.SetAsh);
        Assert.Equal((byte)7, result.SetAshContamination);
        Assert.Equal(1, result.QueuedAshChangeCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Null(change.AddHeat);
        Assert.Null(change.AddFuel);
        Assert.Null(change.SetWater);
        Assert.Null(change.SetFuel);
        Assert.Null(change.SetHeat);
        Assert.Null(change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
        Assert.Equal((byte)3, change.SetAsh);
        Assert.Equal((byte)7, change.SetAshContamination);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaDeltaStimulusBeaverExposureQueuesFullFieldStateAtSampledCandidateCells()
    {
        RecordingFireSimulator simulator = new(width: 5, height: 5, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        FireGrid grid = new(simulator.Width, simulator.Height, simulator.Depth);
        int beaverCellIndex = grid.ToIndex(2, 3, 1);
        int[] candidateCellIndices =
        [
            grid.ToIndex(1, 2, 1),
            beaverCellIndex,
            grid.ToIndex(3, 4, 1),
        ];

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.BeaverExposure,
            beaverExposureTarget: TimberbornBeaverFieldExposureQaTarget.Available(
                grid, new BeaverNeighborhood(new("beaver-1", 2, 3, 1), candidateCellIndices),
                sampledBeaverCount: 1));

        Assert.Equal(TimberbornQaFieldTargetSelectors.BeaverExposure, result.TargetSelector);
        Assert.Equal(beaverCellIndex, result.CellIndex);
        Assert.Equal(2, result.X);
        Assert.Equal(3, result.Y);
        Assert.Equal(1, result.Z);
        Assert.Equal("beaver_candidate_cell", result.TargetSource);
        Assert.Equal("beaver-1", result.BeaverExposureTargetBeaverId);
        Assert.Equal(candidateCellIndices.Length, result.BeaverExposureTargetCandidateCells);
        Assert.Equal(1, result.BeaverExposureTargetSampledBeavers);
        Assert.Equal(PackedCell.Heat((ushort)result.SustainedHeatSetCell!.Value), result.SetHeat);
        Assert.Equal(12, result.SustainedHeatRequestedCycleCount);
        Assert.Equal(12, result.SustainedHeatRemainingCycleCount);
        Assert.Equal(candidateCellIndices.Length, simulator.RegisteredChanges.Count);
        Assert.Equal(candidateCellIndices, simulator.RegisteredChanges.Select(static change => change.CellIndex).ToArray());
        FireSimChange change = simulator.RegisteredChanges[1];
        ushort queuedCell = change.SetCell ?? throw new InvalidOperationException("Expected a queued full field state.");
        Assert.Equal((ushort)result.SustainedHeatSetCell.Value, queuedCell);
        Assert.All(simulator.RegisteredChanges, registeredChange => Assert.Null(registeredChange.SetHeat));
        FireVisualSample visualSample = FireVisualField.FromPackedCell(queuedCell);
        Assert.True(visualSample.Smoke >= TimberbornBeaverFieldExposureTelemetry.RespiratorySmokeThreshold);
        Assert.True(visualSample.Smoke < TimberbornBeaverFieldExposureTelemetry.ToxicSmokeThreshold);
        Assert.True(visualSample.Fire < TimberbornBeaverFieldExposureTelemetry.BurnFireThreshold);
    }

    [Fact]
    public void QueueQaDeltaStimulusToxicBeaverExposureQueuesContaminatedSmokeAtSampledCandidateCells()
    {
        RecordingFireSimulator simulator = new(width: 5, height: 5, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        FireGrid grid = new(simulator.Width, simulator.Height, simulator.Depth);
        int beaverCellIndex = grid.ToIndex(2, 3, 1);
        int[] candidateCellIndices =
        [
            grid.ToIndex(1, 2, 1),
            beaverCellIndex,
            grid.ToIndex(3, 4, 1),
        ];

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            "toxic-beaver-exposure",
            beaverExposureTarget: TimberbornBeaverFieldExposureQaTarget.Available(
                grid, new BeaverNeighborhood(new("beaver-1", 2, 3, 1), candidateCellIndices),
                sampledBeaverCount: 1));

        Assert.Equal("toxic-beaver-exposure", result.TargetSelector);
        Assert.Equal(beaverCellIndex, result.CellIndex);
        Assert.Equal(2, result.X);
        Assert.Equal(3, result.Y);
        Assert.Equal(1, result.Z);
        Assert.Equal("beaver_candidate_toxic_smoke_cell", result.TargetSource);
        Assert.Equal("beaver-1", result.BeaverExposureTargetBeaverId);
        Assert.Equal(candidateCellIndices.Length, result.BeaverExposureTargetCandidateCells);
        Assert.Equal(1, result.BeaverExposureTargetSampledBeavers);
        Assert.Equal((byte)5, result.SetSmoke);
        Assert.Equal((byte)7, result.SetSmokeContamination);
        Assert.Equal(candidateCellIndices.Length, result.QueuedSmokeChangeCount);
        Assert.Equal(candidateCellIndices.Length, simulator.RegisteredChanges.Count);
        Assert.Equal(candidateCellIndices, simulator.RegisteredChanges.Select(static change => change.CellIndex).ToArray());
        Assert.All(simulator.RegisteredChanges, registeredChange =>
        {
            Assert.Equal((byte)5, registeredChange.SetSmoke);
            Assert.Equal((byte)7, registeredChange.SetSmokeContamination);
        });
    }

    [Theory]
    [InlineData("beaver-exposure")]
    [InlineData("toxic-beaver-exposure")]
    public void ExposureRepeatsTheOriginalCellsEvenIfTheSelectionBufferIsReused(string selector)
    {
        var simulator = new RecordingFireSimulator(4, 6, 2);
        using var fire = CreateInitializedFireSystem(simulator);
        int[] cells = [37, 38, 39];
        var target = TimberbornBeaverFieldExposureQaTarget.Available(fire.RequireInitializedGrid(),
            new BeaverNeighborhood(new("beaver-1", 2, 3, 1), cells), sampledBeaverCount: 1);
        var receipt = fire.Qa.QueueQaDeltaStimulus(selector, beaverExposureTarget: target);
        var first = simulator.RegisteredChanges.ToArray();
        Assert.Equal(3, receipt.QueuedHeatChangeCount);
        Assert.Equal(cells, first.Select(change => change.CellIndex));

        fire.Tick();
        cells[0] = 40;
        simulator.FailNextTick = true;
        Assert.Throws<InvalidOperationException>(() => fire.Tick());
        Assert.Equal(first, simulator.RegisteredChanges.Skip(first.Length));
        Assert.Equal([37, 38, 39], fire.Qa.QaDeltaStimulusSustainedHeatState!.CellIndices);

        for (int i = 0; i < 12; i++) fire.Tick();
        Assert.Equal(12, fire.Qa.QaDeltaStimulusSustainedHeatState.CompletedCycleCount);
        Assert.Equal(12 * first.Length, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges.Chunk(first.Length), batch => Assert.Equal(first, batch));
    }

    [Fact]
    public void SwitchingFromToxicSmokeToCropHeatReplacesTheWholeBatch()
    {
        var simulator = new RecordingFireSimulator(4, 6, 2);
        using var fire = CreateInitializedFireSystem(simulator);
        fire.Qa.QueueQaDeltaStimulus("toxic-beaver-exposure", beaverExposureTarget:
            TimberbornBeaverFieldExposureQaTarget.Available(fire.RequireInitializedGrid(),
                new BeaverNeighborhood(new("beaver-1", 2, 3, 1), [37, 38, 39]), sampledBeaverCount: 1));
        fire.Tick();
        simulator.RegisteredChanges.Clear();

        var receipt = fire.Qa.QueueQaDeltaStimulus(selectedCropTarget: new(32, 0, 2, 1, "selected_crop_target"));
        Assert.Equal(1, receipt.QueuedHeatChangeCount);
        Assert.Null(receipt.QueuedSmokeChangeCount);
        Assert.Null(receipt.SetSmoke);
        Assert.Null(receipt.SetSmokeContamination);
        fire.Tick();
        fire.Tick();
        Assert.Equal(2, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, change => Assert.Equal(new FireSimChange(32, SetHeat: 15), change));
    }

    [Fact]
    public void ReinitializingTheFieldDropsThePendingExposureAndItsFootprint()
    {
        var simulator = new RecordingFireSimulator(4, 6, 2);
        using var fire = CreateInitializedFireSystem(simulator);
        var grid = fire.RequireInitializedGrid();
        fire.Qa.QueueQaDeltaStimulus("toxic-beaver-exposure", beaverExposureTarget:
            TimberbornBeaverFieldExposureQaTarget.Available(grid,
                new BeaverNeighborhood(new("beaver-1", 2, 3, 1), [37, 38, 39]), sampledBeaverCount: 1));
        fire.Initialize(grid, []);
        simulator.RegisteredChanges.Clear();
        fire.Tick();

        Assert.Null(fire.Qa.QaDeltaStimulusSustainedHeatState);
        Assert.Empty(simulator.RegisteredChanges);
    }

    [Fact]
    public void QueueQaDeltaStimulusBeaverExposureDoesNotQueueWhenPositionSamplingIsUnavailable()
    {
        RecordingFireSimulator simulator = new(width: 5, height: 5, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => fireSystem.Qa.QueueQaDeltaStimulus(
                TimberbornQaFieldTargetSelectors.BeaverExposure,
                beaverExposureTarget: TimberbornBeaverFieldExposureQaTarget.Unavailable(
                    "position_missing",
                    skippedNoPositionApiCount: 1)));

        Assert.Contains("position_missing", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
    }

    [Fact]
    public void QueueQaDeltaStimulusTargetsRegisteredCropDepthBeforeCenterFallback()
    {
        RecordingFireSimulator simulator = new(width: 50, height: 50, depth: 23);
        TimberbornFireSystem fireSystem = new(simulator);
        FireGrid grid = new(50, 50, 23);
        int cropCellIndex = grid.ToIndex(25, 25, 3);
        TimberbornBurnDamageTargetState cropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi-25-25-3",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [cropCellIndex, grid.ToIndex(25, 26, 3)],
            ["Kohlrabi"]);
        TimberbornBurnDamageTargetState treeTarget = CreateOrganicBurnDamageState(
            "tree-center",
            "Tree.Pine",
            TimberbornBurnDamageTargetKind.Tree,
            [grid.ToIndex(25, 25, 4)],
            ["Log"]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            targetSelector: TimberbornQaFieldTargetSelectors.Crop,
            burnDamageTargets: new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [treeTarget.TargetKey] = treeTarget,
                [cropTarget.TargetKey] = cropTarget,
            });

        Assert.Equal(cropCellIndex, result.CellIndex);
        Assert.Equal(25, result.X);
        Assert.Equal(25, result.Y);
        Assert.Equal(3, result.Z);
        Assert.Equal("registered_crop_target", result.TargetSource);
        Assert.Equal(2, result.RegisteredBurnDamageTargetCount);
        Assert.Equal(1, result.RegisteredCropBurnTargetCount);
        Assert.Equal(2, result.RegisteredCropBurnOwnedCellCount);
        Assert.Equal("crop-kohlrabi-25-25-3", result.BurnDamageTargetKey);
        Assert.Equal("Crop.Kohlrabi", result.BurnDamageSpecId);
        Assert.Equal(TimberbornBurnDamageTargetKind.Crop, result.BurnDamageTargetKind);
        Assert.Equal(2, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte?)1, result.BurnDamageProbeFuel);
        Assert.Equal((byte?)0, result.BurnDamageSpendFuel);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        Assert.Null(result.SustainedHeatRequestedCycleCount);
        Assert.Null(result.SustainedHeatRemainingCycleCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(cropCellIndex, change.CellIndex);
        Assert.Null(change.SetWater);
        Assert.Equal((byte)1, change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
        Assert.Equal((byte)3, change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
    }

    [Fact]
    public void QueueQaDeltaStimulusTargetsSelectedCropBeforeAutomaticRegisteredCrop()
    {
        RecordingFireSimulator simulator = new(width: 50, height: 50, depth: 23);
        TimberbornFireSystem fireSystem = new(simulator);
        FireGrid grid = new(50, 50, 23);
        int automaticCropCellIndex = grid.ToIndex(25, 25, 3);
        int selectedCropCellIndex = grid.ToIndex(7, 8, 2);
        TimberbornBurnDamageTargetState automaticCropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi-auto",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [automaticCropCellIndex],
            ["Kohlrabi"]);
        TimberbornBurnDamageTargetState selectedCropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi-selected",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [selectedCropCellIndex],
            ["Kohlrabi"]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            targetSelector: TimberbornQaFieldTargetSelectors.Crop,
            burnDamageTargets: new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [automaticCropTarget.TargetKey] = automaticCropTarget,
                [selectedCropTarget.TargetKey] = selectedCropTarget,
            },
            selectedCropTarget: new TimberbornQaSelectedCropTarget(
                selectedCropCellIndex,
                7,
                8,
                2,
                "selected_crop_target"));

        Assert.Equal(selectedCropCellIndex, result.CellIndex);
        Assert.Equal("selected_crop_target", result.TargetSource);
        Assert.Equal("crop-kohlrabi-selected", result.BurnDamageTargetKey);
        Assert.Equal(TimberbornBurnDamageTargetKind.Crop, result.BurnDamageTargetKind);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        Assert.Equal(2, result.RegisteredCropBurnTargetCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(selectedCropCellIndex, change.CellIndex);
        Assert.Null(change.SetWater);
        Assert.Equal((byte)1, change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
        Assert.Equal((byte)3, change.SetFlammability);
        Assert.Null(change.SetBurningLevel);
        Assert.Null(change.SetTerrain);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BushProbeReportsTheRegisteredFallbackEvenWithACropSelected(bool selectCrop)
    {
        RecordingFireSimulator simulator = new(width: 50, height: 50, depth: 23);
        TimberbornFireSystem fireSystem = new(simulator);
        FireGrid grid = new(50, 50, 23);
        int cropCellIndex = grid.ToIndex(25, 25, 3);
        int bushCellIndex = grid.ToIndex(8, 9, 2);
        TimberbornBurnDamageTargetState cropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [cropCellIndex],
            ["Kohlrabi"]);
        TimberbornBurnDamageTargetState bushTarget = CreateOrganicBurnDamageState(
            "resource-blueberry-bush",
            "BlueberryBush",
            TimberbornBurnDamageTargetKind.Resource,
            [bushCellIndex],
            ["Blueberry"]);

        var targets = new[] { cropTarget, bushTarget }.ToDictionary(t => t.TargetKey);
        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            targetSelector: TimberbornQaFieldTargetSelectors.Bush,
            burnDamageTargets: targets,
            selectedCropTarget: selectCrop
                ? TimberbornSelectedCropTargetProvider.ResolveSelectedTarget(grid, targets, [cropCellIndex])
                : null);

        Assert.Equal(TimberbornQaFieldTargetSelectors.Bush, result.TargetSelector);
        Assert.Equal(bushCellIndex, result.CellIndex);
        Assert.Equal("resource-blueberry-bush", result.BurnDamageTargetKey);
        Assert.Equal("registered_crop_target", result.TargetSource);
        Assert.Equal("BlueberryBush", result.BurnDamageSpecId);
        Assert.Equal(TimberbornBurnDamageTargetKind.Resource, result.BurnDamageTargetKind);
        Assert.Equal(2, result.RegisteredCropBurnTargetCount);
        FireSimChange change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(bushCellIndex, change.CellIndex);
        Assert.Equal((byte)1, change.SetFuel);
        Assert.Equal((byte)15, change.SetHeat);
    }

    [Fact]
    public void QaDeltaStimulusSustainsMaxHeatSetCellAcrossTwelveSuccessfulDispatches()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = new(simulator);
        FireGrid grid = new(4, 6, 2);
        int selectedCropCellIndex = grid.ToIndex(1, 3, 1);
        TimberbornBurnDamageTargetState selectedCropTarget = CreateOrganicBurnDamageState(
            "crop-kohlrabi-selected",
            "Crop.Kohlrabi",
            TimberbornBurnDamageTargetKind.Crop,
            [selectedCropCellIndex],
            ["Kohlrabi"]);
        TimberbornQaDeltaStimulusResult queued = fireSystem.Qa.QueueQaDeltaStimulus(
            burnDamageTargets: new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [selectedCropTarget.TargetKey] = selectedCropTarget,
            });

        Enumerable.Range(0, 12)
            .ToList()
            .ForEach(_ => fireSystem.Tick());

        TimberbornQaDeltaStimulusSustainedHeatState state =
            Assert.IsType<TimberbornQaDeltaStimulusSustainedHeatState>(
                fireSystem.Qa.QaDeltaStimulusSustainedHeatState);
        Assert.Equal(12, simulator.TickCallCount);
        Assert.Equal(12, simulator.RegisteredChanges.Count);
        Assert.All(simulator.RegisteredChanges, change =>
        {
            Assert.Equal(queued.CellIndex, change.CellIndex);
            Assert.Null(change.SetCell);
            Assert.Equal((byte)15, change.SetHeat);
        });
        Assert.Equal(12, state.RequestedCycleCount);
        Assert.Equal(12, state.CompletedCycleCount);
        Assert.Equal(0, state.RemainingCycleCount);
        Assert.Null(state.QueuedCycleNumber);
        Assert.Equal(12u, state.LastCompletedTick);
        Assert.False(state.IsActive);
    }

    [Fact]
    public void SelectedBlueberryHarvestableResolvesToRegisteredOrganicResourceTarget()
    {
        FireGrid grid = new(50, 50, 23);
        int selectedBlueberryCellIndex = grid.ToIndex(11, 12, 2);
        TimberbornBurnDamageTargetState blueberryTarget = CreateOrganicBurnDamageState(
            "harvestable-blueberry-selected",
            "BlueberryBush",
            TimberbornBurnDamageTargetKind.Resource,
            [selectedBlueberryCellIndex],
            ["Berries"]);

        TimberbornQaSelectedCropTarget target = TimberbornSelectedCropTargetProvider.ResolveSelectedTarget(
            grid,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [blueberryTarget.TargetKey] = blueberryTarget,
            },
            [selectedBlueberryCellIndex]);

        Assert.Equal(new TimberbornQaSelectedCropTarget(
            selectedBlueberryCellIndex,
            11,
            12,
            2,
            "selected_crop_target"), target);
    }

    [Fact]
    public void SelectedCuttableLogResourceDoesNotResolveAsCropTarget()
    {
        FireGrid grid = new(50, 50, 23);
        int selectedLogCellIndex = grid.ToIndex(11, 12, 2);
        TimberbornBurnDamageTargetState logTarget = CreateOrganicBurnDamageState(
            "cuttable-oak-log-selected",
            "Tree.Oak",
            TimberbornBurnDamageTargetKind.Resource,
            [selectedLogCellIndex],
            ["Log"]);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            TimberbornSelectedCropTargetProvider.ResolveSelectedTarget(
                grid,
                new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
                {
                    [logTarget.TargetKey] = logTarget,
                },
                [selectedLogCellIndex]));

        Assert.Equal(
            "Selected Timberborn object did not resolve to a registered crop or harvestable burn-damage target.",
            exception.Message);
    }
}
