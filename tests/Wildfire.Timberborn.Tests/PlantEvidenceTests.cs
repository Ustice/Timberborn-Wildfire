using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class PlantEvidenceTests
{
    private static readonly TimberbornNamedYieldMaterial Wood = new(
        TimberbornCapturedYieldRole.Cuttable, "Wood", "Log", 2, "Log", 2, false, true);
    private static readonly TimberbornNamedYieldMaterial Fruit = new(
        TimberbornCapturedYieldRole.Gatherable, "Fruit", "", 0, "Blueberry", 1, false, false);
    private static readonly TimberbornNamedYieldMaterial Crop = new(
        TimberbornCapturedYieldRole.Cuttable, "Crop", "", 0, "Kohlrabi", 1, true, false);

    [Fact]
    public void CapturedPrimaryNeverSubstitutesFruitForAbsentOrAmbiguousWood()
    {
        var tree = CapturedYieldFacts.Read([Fruit, Wood], TimberbornInitialBodyShape.Tree);
        Assert.True(tree.Classified);
        Assert.False(tree.Enabled);
        Assert.Same(Wood, tree.Primary);
        Assert.Null(CapturedYieldFacts.Read([Fruit], TimberbornInitialBodyShape.Tree).Primary);
        Assert.Null(CapturedYieldFacts.Read([Wood, Crop, Fruit], TimberbornInitialBodyShape.Tree).Primary);
        Assert.Same(Fruit, CapturedYieldFacts.Read([Fruit], TimberbornInitialBodyShape.Vegetation).Primary);
        Assert.Same(Crop, CapturedYieldFacts.Read([Fruit, Crop], TimberbornInitialBodyShape.Crop).Primary);
        Assert.Null(CapturedYieldFacts.Read([Fruit, Fruit], TimberbornInitialBodyShape.Crop).Primary);
        var unknown = new TimberbornNamedYieldMaterial(TimberbornCapturedYieldRole.Unclassified,
            "Other", "Log", 1, "Log", 1, false, true);
        var mixed = CapturedYieldFacts.Read([unknown, Wood], TimberbornInitialBodyShape.Tree);
        Assert.False(mixed.Classified);
        Assert.True(mixed.Enabled);
        Assert.Same(Wood, mixed.Primary);
    }

    [Fact]
    public void SecondaryYieldStillReportsAllCompositionGaps()
    {
        var unknown = new TimberbornNamedYieldMaterial(TimberbornCapturedYieldRole.Unclassified,
            "Other", "", 0, "UnknownFixture", 1, false, false);
        var body = new TimberbornInitialMaterialBody(Guid.NewGuid(), "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), 0)], [Wood, unknown], [], null);

        Assert.Same(Wood, body.YieldFacts.Primary);
        Assert.Contains(TimberbornInitialCompositionGap.UnclassifiedYield, body.CompositionGaps);
        Assert.Contains(TimberbornInitialCompositionGap.YieldUnavailable, body.CompositionGaps);
        Assert.Contains(TimberbornInitialCompositionGap.UnknownGoodProfile, body.CompositionGaps);
    }

    [Fact]
    public void HarvestNeedsExactlyOneEmptyPersistentCuttableYield()
    {
        var empty = new TimberbornNamedYieldMaterial(TimberbornCapturedYieldRole.Cuttable,
            "Cut", "Log", 0, "Log", 2, false, false);
        static TimberbornInitialMaterialBody Harvest(params TimberbornNamedYieldMaterial[] yields) =>
            new(Guid.NewGuid(), "Pine", TimberbornInitialBodyShape.Tree, [new(new(0, 0, 0), 0)],
                yields, [], null, isHarvestedTree: true);

        Assert.True(Harvest(empty, Fruit).IsHarvestedTree);
        Assert.Throws<ArgumentException>(() => Harvest(Fruit));
        Assert.Throws<ArgumentException>(() => Harvest(Wood));
        Assert.Throws<ArgumentException>(() => Harvest(Crop));
        Assert.Throws<ArgumentException>(() => Harvest(empty, Crop));
    }

    [Fact]
    public void TreeNeedsOnePersistentWoodSourceAndMayHaveFruit()
    {
        Assert.Same(Wood, TimberbornPlantEvidence.SingleCuttable([Fruit, Wood], crop: false));
        Assert.Null(TimberbornPlantEvidence.SingleCuttable([Wood, Wood], crop: false));
        Assert.Null(TimberbornPlantEvidence.SingleCuttable([Fruit], crop: false));
        Assert.Null(TimberbornPlantEvidence.SingleCuttable([Crop], crop: false));
    }

    [Fact]
    public void CropNeedsOneRemovableSourceEvenWhenHarvestIsDisabled()
    {
        Assert.Same(Crop, TimberbornPlantEvidence.SingleCuttable([Crop], crop: true));
        Assert.Null(TimberbornPlantEvidence.SingleCuttable([Wood], crop: true));
        Assert.Null(TimberbornPlantEvidence.SingleCuttable([Crop, Fruit], crop: true));
        Assert.Null(TimberbornPlantEvidence.SingleCuttable([], crop: true));
    }
}
