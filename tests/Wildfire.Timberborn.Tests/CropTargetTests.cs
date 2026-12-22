using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class CropTargetTests
{
    private static readonly FireGrid Grid = new(8, 4, 2);

    [Theory]
    [InlineData("Kohlrabi(Clone)", true, true)]
    [InlineData("BlueberryBush", false, true)]
    [InlineData("BlueberryTree", false, false)]
    [InlineData("OakStump", false, false)]
    public void CropFuelAndScorchedPlantModelsKeepDistinctEligibility(string name, bool crop, bool model)
    {
        Assert.Equal(crop, TimberbornCropNames.IsCrop(name));
        Assert.Equal(model, TimberbornCropNames.HasCropOrBushModel(name));
    }

    [Fact]
    public void SharedSpecKeepsFirstDescriptorButEachPlantKeepsItsOwnYield()
    {
        var targets = TimberbornLiveCropBurnDamageTargetCollector.CollectCandidates(Grid,
        [
            new("outside", "Corn", "Corn", 7, [new(8, 0, 0)]),
            new("first", "Corn", "Corn", 2, [new(1, 0, 0), new(1, 0, 0), new(2, -1, 0)]),
            new("second", "Corn", "Corn", 5, [new(2, 0, 0)]),
        ]);

        var descriptor = Assert.Single(targets.Descriptors);
        Assert.Equal(2, Assert.Single(descriptor.ResourceYields).Amount);
        Assert.Equal(["first", "second"], targets.Registrations.Select(r => r.TargetKey.StableId));
        Assert.Equal([new TimberbornCellCoordinates(1, 0, 0)], targets.Registrations[0].OwnedCells);
        Assert.Equal([2, 5], targets.Registrations.Select(r => Assert.Single(r.DescriptorOverride!.ResourceYields).Amount));
    }

    [Fact]
    public void BeforeHarvestOnlyAnExplicitlyBurnablePlantHasFuel()
    {
        var targets = TimberbornLiveCropBurnDamageTargetCollector.CollectCandidates(Grid,
        [
            new("known", "Corn", "Corn", 0, [new(0, 0, 0)]),
            new("unknown", "PaperPlant", "Paper", 0, [new(1, 0, 0)], TimberbornLiveYieldSource.Gatherable),
        ]);

        Assert.Equal("known", Assert.Single(targets.Registrations).TargetKey.StableId);
        Assert.Equal(1, Assert.Single(Assert.Single(targets.Descriptors).ResourceYields).Amount);
    }

    [Fact]
    public void SelectionPrefersSmallestPlantThenStableIdThenLowestMatchingCell()
    {
        static TimberbornBurnDamageTargetState Plant(string id, params int[] cells) =>
            new(new(id), "Corn", TimberbornBurnDamageTargetKind.Crop, TimberbornBurnMaterialKind.Organic,
                1, 1, 1, 0, 0, cells, [], ["Corn"]);

        var targets = new[]
        {
            Plant("a", 1, 2, 3),
            Plant("c", 4, 5),
            Plant("b", 7, 6),
            Plant("oak", 0) with { TargetKind = TimberbornBurnDamageTargetKind.Tree },
        }.ToDictionary(t => t.TargetKey);

        var selected = TimberbornSelectedCropTargetProvider.ResolveSelectedTarget(
            Grid, targets, [-1, 0, 1, 4, 7, 6, 6, Grid.CellCount]);

        Assert.Equal(new TimberbornQaSelectedCropTarget(6, 6, 0, 0, "selected_crop_target"), selected);
    }

    [Fact]
    public void SelectionCanDescribeAPlantWithAnUnavailableYieldAndACyclicYielder()
    {
        var plant = new Gatherable();
        TimberbornCellCoordinates[] cells = [new(-1, 0, 0), new(3, 1, 1), new(0, 0, 2)];
        var diagnostics = TimberbornSelectedCropTargetDiagnostics.DescribeSelection(
            "selected", "plant", "PaperPlant(Clone)", "PaperPlant(Clone)", [plant, plant], cells, Grid);

        Assert.Equal(3, diagnostics.OccupiedCellCount);
        Assert.Equal(1, diagnostics.OccupiedInGridCellCount);
        Assert.Equal(2, diagnostics.ComponentCount);
        Assert.Equal(typeof(Gatherable).FullName, diagnostics.ComponentTypes);
        Assert.Equal($"{typeof(Gatherable).FullName}:Yielder:Spec:Good:Paper:3", diagnostics.YieldDebug);

        var targets = SelectedCropComponents.CollectSelectedObject(
            Grid, "plant", "PaperPlant(Clone)", [plant], cells);
        Assert.Equal(3, Assert.Single(Assert.Single(targets.Descriptors).ResourceYields).Amount);
    }

    private sealed class Gatherable
    {
        public Yielder Yielder { get; } = new();
    }

    private sealed class Yielder
    {
        public Good Yield => throw new InvalidOperationException();
        public Spec YielderSpec => new(this);
    }

    private sealed record Spec(Yielder Yielder)
    {
        public Good Yield => new("Paper", 3);
    }

    private sealed record Good(string Id, int Amount);
}
