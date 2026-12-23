using Wildfire.Core;
using Selectors = Wildfire.Timberborn.Qa.TimberbornQaFieldTargetSelectors;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Theory]
    [InlineData(Selectors.Default, false)]
    [InlineData(Selectors.Default, true)]
    [InlineData(Selectors.Crop, false)]
    [InlineData(Selectors.Crop, true)]
    [InlineData(Selectors.Bush, true)]
    public void FirstSelectedPlantIsAvailableToTheSameCommand(string selector, bool bush)
    {
        var simulator = new RecordingFireSimulator(4, 2, 1);
        using var fire = CreateInitializedFireSystem(simulator);
        var damage = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog([]));
        var selection = new PlantSelection(bush);
        var log = new RecordingFireLogSink();

        var result = QaCropProbe.Queue(fire, selector, damage, selection, log);

        Assert.Equal([0, 1], selection.OwnerCounts);
        Assert.Equal(1, selection.Collections);
        Assert.Equal("wildfire_timberborn_selected_crop_target_registered targets=1 owned_cells=1",
            Assert.Single(log.InfoMessages));
        Assert.Equal("selected_crop_target", result.TargetSource);
        Assert.Equal(1, result.RegisteredBurnDamageTargetCount);
        Assert.Equal(1, result.RegisteredCropBurnTargetCount);
        Assert.Equal(1, result.RegisteredCropBurnOwnedCellCount);
        Assert.Equal(2, result.CellIndex);
        var change = Assert.Single(simulator.RegisteredChanges);
        Assert.Equal(2, change.CellIndex);
        Assert.Null(change.SetCell);
        Assert.Equal((byte)15, change.SetHeat);
        Assert.Equal(selector != Selectors.Default, change.SetFuel.HasValue);
    }

    [Fact]
    public void UnresolvedSelectionNeverReplacesAnotherRegisteredPlant()
    {
        var simulator = new RecordingFireSimulator(4, 2, 1);
        using var fire = CreateInitializedFireSystem(simulator);
        var damage = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog([]));
        var grid = fire.RequireInitializedGrid();
        var other = TimberbornLiveCropBurnDamageTargetCollector.CollectCandidates(grid,
            [new("other", "Corn", "Corn", 2, [new(1, 0, 0)])]);
        damage.RegisterTargets(grid, other.Registrations, other.Descriptors);
        var selection = new PlantSelection(false);

        Assert.Throws<InvalidOperationException>(() =>
            QaCropProbe.Queue(fire, Selectors.Crop, damage, selection, new RecordingFireLogSink()));

        Assert.Equal([1], selection.OwnerCounts);
        Assert.Equal(0, selection.Collections);
        Assert.Equal("other", Assert.Single(damage.States).Key.StableId);
        Assert.Empty(simulator.RegisteredChanges);
    }

    [Fact]
    public void BushProbeStillRequiresAHarvestableResourceAfterRegistration()
    {
        var simulator = new RecordingFireSimulator(4, 2, 1);
        using var fire = CreateInitializedFireSystem(simulator);
        var damage = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog([]));

        var failure = Assert.Throws<InvalidOperationException>(() =>
            QaCropProbe.Queue(fire, Selectors.Bush, damage, new PlantSelection(false), new RecordingFireLogSink()));

        Assert.Contains("No crop or harvestable", failure.Message);
        Assert.Equal(TimberbornBurnDamageTargetKind.Crop, Assert.Single(damage.States).Value.TargetKind);
        Assert.Empty(simulator.RegisteredChanges);
    }

    private sealed class PlantSelection(bool bush) : IQaCropSelection
    {
        public List<int> OwnerCounts { get; } = [];
        public int Collections { get; private set; }

        public TimberbornQaSelectedCropTarget? FindSelectedTarget(FireGrid grid,
            IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states)
        {
            OwnerCounts.Add(states.Count);
            return TimberbornSelectedCropTargetProvider.ResolveSelectedTarget(grid, states, [2]);
        }

        public TimberbornLiveCropBurnDamageTargets CollectSelectedTargets(FireGrid grid)
        {
            Collections++;
            return TimberbornLiveCropBurnDamageTargetCollector.CollectCandidates(grid, bush
                ? [new("bush", "BlueberryBush", "Berries", 2, [new(2, 0, 0)], TimberbornLiveYieldSource.Gatherable)]
                : [new("plant", "Corn", "Corn", 2, [new(2, 0, 0)])]);
        }
    }
}
