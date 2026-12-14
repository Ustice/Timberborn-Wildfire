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
