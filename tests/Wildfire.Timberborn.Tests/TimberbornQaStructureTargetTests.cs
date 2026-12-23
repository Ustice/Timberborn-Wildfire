using Wildfire.Core;
using Wildfire.Unity;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Fact]
    public void QueueQaDeltaStimulusInfrastructureProbeRequiresTwf075OwnedTarget()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            });

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => fireSystem.Qa.QueueQaDeltaStimulus(TimberbornQaFieldTargetSelectors.Infrastructure));

        Assert.Contains("requires registered TWF-075 burn-damage targets", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaDeltaStimulusBuildingProbeSpendsEnoughFuelForConstructionRollback()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        TimberbornBurnDamageTargetState state = CreateBurnDamageState(
            "structure:owned",
            "GathererFlag.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 12,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 0,
            ownedCellIndices: [38]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Building,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [state.TargetKey] = state,
            });

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Building, result.MaterialClass);
        Assert.Equal("structure:owned", result.BurnDamageTargetKey);
        Assert.Equal("GathererFlag.Folktails(Clone)", result.BurnDamageSpecId);
        Assert.Equal(30, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)12, result.BurnDamageProbeFuel);
        Assert.Equal((byte)9, result.BurnDamageSpendFuel);
        Assert.Equal(3, result.BurnDamageProbeFuel - result.BurnDamageSpendFuel);
        Assert.Equal(2, result.QueuedHeatChangeCount);

        fireSystem.Tick();
        fireSystem.Tick();

        FireSimChange spendChange = Assert.Single(simulator.RegisteredChanges.Skip(1));
        Assert.Equal(38, spendChange.CellIndex);
        Assert.Equal((byte)9, spendChange.SetFuel);
        Assert.Equal((byte)15, spendChange.SetHeat);
        Assert.Equal((byte)2, spendChange.SetFlammability);
    }

    [Fact]
    public void QueueQaDeltaStimulusBuildingProbeSelectsStructureWithAcceptanceCapacity()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(simulator);
        TimberbornBurnDamageTargetState almostSpentState = CreateBurnDamageState(
            "structure:aaa-almost-spent",
            "WindTurbine.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 5,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 28,
            ownedCellIndices: [38]);
        TimberbornBurnDamageTargetState lowCapacityState = CreateBurnDamageState(
            "structure:bbb-low-capacity",
            "GathererFlag.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 6,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 27,
            ownedCellIndices: [39]);
        TimberbornBurnDamageTargetState highCapacityState = CreateBurnDamageState(
            "structure:zzz-high-capacity",
            "LumberMill.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 8,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 22,
            ownedCellIndices: [40]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Building,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [almostSpentState.TargetKey] = almostSpentState,
                [lowCapacityState.TargetKey] = lowCapacityState,
                [highCapacityState.TargetKey] = highCapacityState,
            });

        Assert.Equal(40, result.CellIndex);
        Assert.Equal("structure:zzz-high-capacity", result.BurnDamageTargetKey);
        Assert.Equal("LumberMill.Folktails(Clone)", result.BurnDamageSpecId);
        Assert.Equal(8, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)8, result.BurnDamageProbeFuel);
        Assert.Equal((byte)5, result.BurnDamageSpendFuel);
        Assert.Equal(3, result.BurnDamageProbeFuel - result.BurnDamageSpendFuel);

        fireSystem.Tick();
        fireSystem.Tick();

        FireSimChange spendChange = Assert.Single(simulator.RegisteredChanges.Skip(1));
        Assert.Equal(40, spendChange.CellIndex);
        Assert.Equal((byte)5, spendChange.SetFuel);
    }

    [Fact]
    public void QueueQaDeltaStimulusLodgeProbeSelectsImportedLodgeOnly()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateBuildingSource(2, 3, 1, "Lodge.Folktails(Clone)", 77u),
            new TimberbornBuildingAdapter().CreateBuildingSource(3, 3, 1, "LumberMill.Folktails(Clone)", 88u));
        TimberbornBurnDamageTargetState lodgeState = CreateBurnDamageState(
            "structure:lodge-folktails",
            "Lodge.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 8,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 22,
            ownedCellIndices: [38]);
        TimberbornBurnDamageTargetState lumberMillState = CreateBurnDamageState(
            "structure:lumber-mill",
            "LumberMill.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 12,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 0,
            ownedCellIndices: [39]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Lodge,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [lodgeState.TargetKey] = lodgeState,
                [lumberMillState.TargetKey] = lumberMillState,
            });

        Assert.Equal(TimberbornQaFieldTargetSelectors.Lodge, result.TargetSelector);
        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Building, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal("structure:lodge-folktails", result.BurnDamageTargetKey);
        Assert.Equal("Lodge.Folktails(Clone)", result.BurnDamageSpecId);
        Assert.Equal(TimberbornBurnDamageTargetKind.Structure, result.BurnDamageTargetKind);
        Assert.Equal(8, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)8, result.BurnDamageProbeFuel);
        Assert.Equal((byte)5, result.BurnDamageSpendFuel);
        Assert.Equal(2, result.QueuedHeatChangeCount);

        FireSimChange primeChange = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, primeChange.CellIndex);
        Assert.Equal((byte)8, primeChange.SetFuel);
        Assert.Equal((byte)15, primeChange.SetHeat);
        Assert.Equal((byte)2, primeChange.SetFlammability);
    }

    [Fact]
    public void QueueQaDeltaStimulusLodgeProbeRequiresImportedLodgeTarget()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateBuildingSource(3, 3, 1, "LumberMill.Folktails(Clone)", 88u));
        TimberbornBurnDamageTargetState lodgeState = CreateBurnDamageState(
            "structure:lodge-folktails",
            "Lodge.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 8,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 22,
            ownedCellIndices: [38]);
        TimberbornBurnDamageTargetState nonLodgeState = CreateBurnDamageState(
            "structure:lumber-mill",
            "LumberMill.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Structure,
            fuelValue: 12,
            flammability: 2,
            damageCapacity: 30,
            damageTaken: 0,
            ownedCellIndices: [39]);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            fireSystem.Qa.QueueQaDeltaStimulus(
                TimberbornQaFieldTargetSelectors.Lodge,
                new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
                {
                    [lodgeState.TargetKey] = lodgeState,
                    [nonLodgeState.TargetKey] = nonLodgeState,
                }));

        Assert.Contains("No TWF-075 burn-damage owned target was found for QA selector 'lodge'", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Fact]
    public void QueueQaDeltaStimulusInfrastructureStagesBurnDamageFuelSpendOnTwf075OwnedCell()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            });
        TimberbornBurnDamageTargetState state = CreateBurnDamageState(
            "infrastructure-target",
            "PowerWheel",
            TimberbornBurnDamageTargetKind.Infrastructure,
            fuelValue: 6,
            flammability: 2,
            damageCapacity: 10,
            damageTaken: 3,
            ownedCellIndices: [38]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Infrastructure,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [state.TargetKey] = state,
            });

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Infrastructure, result.MaterialClass);
        Assert.Equal(77u, result.CompanionTargetId);
        Assert.Equal("infrastructure-target", result.BurnDamageTargetKey);
        Assert.Equal("PowerWheel", result.BurnDamageSpecId);
        Assert.Equal(TimberbornBurnDamageTargetKind.Infrastructure, result.BurnDamageTargetKind);
        Assert.Equal(7, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)6, result.BurnDamageProbeFuel);
        Assert.Equal((byte)5, result.BurnDamageSpendFuel);
        Assert.Equal((byte)15, result.SetHeat);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        FireSimChange primeChange = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(38, primeChange.CellIndex);
        Assert.Null(primeChange.SetWater);
        Assert.Equal((byte)6, primeChange.SetFuel);
        Assert.Equal((byte)15, primeChange.SetHeat);
        Assert.Equal((byte)2, primeChange.SetFlammability);
        Assert.Null(primeChange.SetBurningLevel);
        Assert.Null(primeChange.SetTerrain);
        Assert.Equal(1, fireSystem.RegisteredChangeCountSinceLastDispatch);

        fireSystem.Tick();

        Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);

        fireSystem.Tick();

        Assert.Equal(2, simulator.RegisteredChanges.Count);
        FireSimChange spendChange = simulator.RegisteredChanges[1];
        Assert.Equal(38, spendChange.CellIndex);
        Assert.Null(spendChange.SetWater);
        Assert.Equal((byte)5, spendChange.SetFuel);
        Assert.Equal((byte)15, spendChange.SetHeat);
        Assert.Equal((byte)2, spendChange.SetFlammability);
        Assert.Null(spendChange.SetBurningLevel);
        Assert.Null(spendChange.SetTerrain);
        Assert.Equal(0, fireSystem.RegisteredChangeCountSinceLastDispatch);
    }

    [Theory]
    [InlineData(TimberbornQaFieldTargetSelectors.PowerInfrastructure, "power_infrastructure:owned", "PowerWheel")]
    [InlineData(TimberbornQaFieldTargetSelectors.WaterInfrastructure, "water_infrastructure:owned", "WaterPump")]
    public void QueueQaDeltaStimulusInfrastructureSelectorsRequireMatchingOwnedPrefix(
        string selector,
        string expectedTargetKey,
        string expectedSpecId)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            },
            new TimberbornBuildingAdapter().CreateNonBurnableSource(3, 3, 1) with
            {
                CompanionTargetId = 88u,
            });
        TimberbornBurnDamageTargetState powerState = CreateBurnDamageState(
            "power_infrastructure:owned",
            "PowerWheel",
            TimberbornBurnDamageTargetKind.Infrastructure,
            fuelValue: 6,
            flammability: 2,
            damageCapacity: 10,
            damageTaken: 3,
            ownedCellIndices: [38]);
        TimberbornBurnDamageTargetState waterState = CreateBurnDamageState(
            "water_infrastructure:owned",
            "WaterPump",
            TimberbornBurnDamageTargetKind.Infrastructure,
            fuelValue: 5,
            flammability: 1,
            damageCapacity: 9,
            damageTaken: 2,
            ownedCellIndices: [39]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            selector,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [powerState.TargetKey] = powerState,
                [waterState.TargetKey] = waterState,
            });

        Assert.Equal(expectedTargetKey, result.BurnDamageTargetKey);
        Assert.Equal(expectedSpecId, result.BurnDamageSpecId);
    }

    [Fact]
    public void QueueQaDeltaStimulusPathInfrastructureAllowsZeroCapacityValidNoOpProbe()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            });
        TimberbornBurnDamageTargetState state = CreateBurnDamageState(
            "path_infrastructure:zero",
            "Path.Folktails(Clone)",
            TimberbornBurnDamageTargetKind.Infrastructure,
            fuelValue: 0,
            flammability: 0,
            damageCapacity: 0,
            damageTaken: 0,
            ownedCellIndices: [38]);

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.PathInfrastructure,
            new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>
            {
                [state.TargetKey] = state,
            });

        Assert.Equal(38, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Infrastructure, result.MaterialClass);
        Assert.Equal("path_infrastructure:zero", result.BurnDamageTargetKey);
        Assert.Equal(0, result.BurnDamageRemainingCapacity);
        Assert.Equal((byte)1, result.BurnDamageProbeFuel);
        Assert.Equal((byte)0, result.BurnDamageSpendFuel);
        Assert.Equal(2, result.QueuedHeatChangeCount);
    }

    [Theory]
    [InlineData(TimberbornQaFieldTargetSelectors.Dynamite, 38, "dynamite:owned", "dynamite")]
    [InlineData(TimberbornQaFieldTargetSelectors.Detonator, 39, "detonator:owned", "detonator")]
    [InlineData(TimberbornQaFieldTargetSelectors.Tunnel, 40, "tunnel:owned", "tunnel")]
    public void QueueQaDeltaStimulusDirectConsequenceSelectorsTargetPlacedCells(
        string selector,
        int expectedCellIndex,
        string expectedStableId,
        string expectedKind)
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(2, 3, 1) with
            {
                CompanionTargetId = 77u,
            },
            new TimberbornBuildingAdapter().CreateNonBurnableSource(3, 3, 1) with
            {
                CompanionTargetId = 88u,
            },
            new TimberbornBuildingAdapter().CreateNonBurnableSource(0, 4, 1) with
            {
                CompanionTargetId = 99u,
            });
        RecordingExplosiveInfrastructureTargetApi explosiveApi = new(
            new TimberbornExplosiveInfrastructureTarget(
                "dynamite:owned",
                TimberbornExplosiveInfrastructureKind.Dynamite,
                38,
                Depth: 3,
                CanTriggerNative: true));
        RecordingDetonatorFireSafetyTargetApi detonatorApi = new(
            new TimberbornDetonatorFireSafetyTarget(
                "detonator:owned",
                39,
                CanDisable: true,
                CanPreserveAutomationState: true));
        RecordingTunnelFireTargetApi tunnelApi = new(
            new TimberbornTunnelFireTarget(
                "tunnel:owned",
                40,
                BottomLevel: 1,
                CanMarkUnstable: true,
                CanExplodeNative: true,
                CanRecover: false));

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            selector,
            explosiveInfrastructureTargetApi: explosiveApi,
            detonatorFireSafetyTargetApi: detonatorApi,
            tunnelFireTargetApi: tunnelApi);

        Assert.Equal(expectedCellIndex, result.CellIndex);
        Assert.Equal(WildfireMaterialClass.Infrastructure, result.MaterialClass);
        Assert.Equal(expectedKind, result.DirectTargetKind);
        Assert.Equal(expectedStableId, result.DirectTargetStableId);
        Assert.True(result.DirectTargetScannedCellCount > 0);
        Assert.Equal((byte)15, result.SetHeat);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        FireSimChange primeChange = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(expectedCellIndex, primeChange.CellIndex);
        Assert.Null(primeChange.SetWater);
        Assert.Equal((byte)15, primeChange.SetFuel);
        Assert.Equal((byte)15, primeChange.SetHeat);
        Assert.Equal((byte)3, primeChange.SetFlammability);
        Assert.Null(primeChange.SetBurningLevel);
        Assert.Null(primeChange.SetTerrain);
        Assert.Equal(0, explosiveApi.NativeTriggerCallCount);
        Assert.Equal(0, detonatorApi.DisableCallCount);
        Assert.Equal(0, tunnelApi.ExplodeCallCount);

        fireSystem.Tick();
        fireSystem.Tick();

        Assert.Equal(2, simulator.RegisteredChanges.Count);
        Assert.Equal(expectedCellIndex, simulator.RegisteredChanges[1].CellIndex);
        Assert.Equal((byte)14, simulator.RegisteredChanges[1].SetFuel);
        Assert.Equal((byte)15, simulator.RegisteredChanges[1].SetHeat);
    }

    [Fact]
    public void QueueQaDeltaStimulusDetonatorAcceptsDynamiteControlFallbackTarget()
    {
        RecordingFireSimulator simulator = new(width: 4, height: 6, depth: 2);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(3, 3, 1) with
            {
                CompanionTargetId = 88u,
            });
        string stableId = $"{TimberbornDetonatorFireSafetyStableIds.DynamiteControlPrefix}owned";
        RecordingDetonatorFireSafetyTargetApi detonatorApi = new(
            new TimberbornDetonatorFireSafetyTarget(
                stableId,
                39,
                CanDisable: true,
                CanPreserveAutomationState: true));

        TimberbornQaDeltaStimulusResult result = fireSystem.Qa.QueueQaDeltaStimulus(
            TimberbornQaFieldTargetSelectors.Detonator,
            explosiveInfrastructureTargetApi: new RecordingExplosiveInfrastructureTargetApi(),
            detonatorFireSafetyTargetApi: detonatorApi,
            tunnelFireTargetApi: new RecordingTunnelFireTargetApi());

        Assert.Equal(39, result.CellIndex);
        Assert.Equal("detonator", result.DirectTargetKind);
        Assert.Equal(stableId, result.DirectTargetStableId);
        Assert.Equal(2, result.QueuedHeatChangeCount);
        Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(0, detonatorApi.DisableCallCount);
    }

    [Theory]
    [InlineData(TimberbornQaFieldTargetSelectors.Dynamite)]
    [InlineData(TimberbornQaFieldTargetSelectors.Detonator)]
    [InlineData(TimberbornQaFieldTargetSelectors.Tunnel)]
    public void QueueQaDeltaStimulusDirectConsequenceSelectorsRequirePlacedTargets(string selector)
    {
        RecordingFireSimulator simulator = new(width: 2, height: 2, depth: 1);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(0, 0, 0));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            fireSystem.Qa.QueueQaDeltaStimulus(
                selector,
                explosiveInfrastructureTargetApi: new RecordingExplosiveInfrastructureTargetApi(),
                detonatorFireSafetyTargetApi: new RecordingDetonatorFireSafetyTargetApi(),
                tunnelFireTargetApi: new RecordingTunnelFireTargetApi()));

        Assert.Contains($"No placed Timberborn target was found for QA selector '{selector}'", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
    }

    [Theory]
    [InlineData(
        TimberbornQaFieldTargetSelectors.Detonator,
        TimberbornDetonatorFireSafetyStableIds.UnavailablePrefix + "0")]
    [InlineData(TimberbornQaFieldTargetSelectors.Tunnel, "tunnel-unavailable:0")]
    public void QueueQaDeltaStimulusDirectConsequenceSelectorsRejectUnavailablePseudoTargets(
        string selector,
        string stableId)
    {
        RecordingFireSimulator simulator = new(width: 2, height: 2, depth: 1);
        TimberbornFireSystem fireSystem = CreateInitializedFireSystem(
            simulator,
            new TimberbornBuildingAdapter().CreateNonBurnableSource(0, 0, 0));
        RecordingDetonatorFireSafetyTargetApi detonatorApi = new(
            new TimberbornDetonatorFireSafetyTarget(
                stableId,
                CellIndex: 0,
                CanDisable: false,
                CanPreserveAutomationState: false));
        RecordingTunnelFireTargetApi tunnelApi = new(
            new TimberbornTunnelFireTarget(
                stableId,
                CellIndex: 0,
                BottomLevel: 0,
                CanMarkUnstable: false,
                CanExplodeNative: false,
                CanRecover: false));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            fireSystem.Qa.QueueQaDeltaStimulus(
                selector,
                explosiveInfrastructureTargetApi: new RecordingExplosiveInfrastructureTargetApi(),
                detonatorFireSafetyTargetApi: detonatorApi,
                tunnelFireTargetApi: tunnelApi));

        Assert.Contains($"No placed Timberborn target was found for QA selector '{selector}'", exception.Message);
        Assert.Empty(simulator.RegisteredChanges);
        Assert.Equal(0, detonatorApi.DisableCallCount);
        Assert.Equal(0, tunnelApi.ExplodeCallCount);
    }
}
