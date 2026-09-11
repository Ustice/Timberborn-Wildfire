using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class UnknownNativeMaterialTests
{
    [Theory]
    [InlineData("building")]
    [InlineData("tree")]
    [InlineData("crop")]
    [InlineData("stock")]
    public void UnknownNativeDefinitionRetainsOccupancyAndIdentityWithoutInventedMaterial(string kind)
    {
        var resources = new TimberbornResourceAdapter();
        var source = kind switch
        {
            "building" => new TimberbornBuildingAdapter().CreateBuildingSource(0, 0, 0, "MysteryBuilding", 42),
            "tree" => resources.CreateTreeSource(0, 0, 0, "MysteryTree", 42),
            "crop" => resources.CreateCropSource(0, 0, 0, "MysteryCrop", 42),
            _ => resources.CreateStockpileResourceSource(0, 0, 0, "MysteryGood", 42),
        };
        var grid = new FireGrid(1, 1, 1);
        var mapper = new TimberbornFireCellMapper();
        var cells = mapper.CreateInitialCells(grid, [source]);
        Assert.Equal(PackedCell.Pack(0, 0, 0, 0, 1, 0), Assert.Single(cells));
        var field = Assert.Single(mapper.CreateMaterialFields(grid, [source]));
        Assert.Equal(WildfireMaterialClass.Unknown, source.MaterialClass);
        Assert.Equal(42u, field.TargetId);
        Assert.Equal(WildfireMaterialFieldState.Unknown, field.State);
    }
}
