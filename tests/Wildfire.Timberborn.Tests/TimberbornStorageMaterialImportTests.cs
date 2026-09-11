using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class TimberbornStorageMaterialImportTests
{
    private static readonly FireGrid Grid = new(1, 1, 1);

    [Fact]
    public void EmptyStorageKeepsItsBodyWithoutInventingFilteredGoods()
    {
        var sources = Sources([]);
        Assert.Single(sources);
        var cell = Cell(sources);
        Assert.Equal(2, PackedCell.Fuel(cell));
        Assert.Equal(1, PackedCell.Flammability(cell));
        var material = Assert.Single(new TimberbornFireCellMapper().CreateMaterialFields(Grid, sources));
        Assert.Equal(WildfireMaterialClass.Storage, material.State.MaterialClass);
        Assert.Equal(23u, material.TargetId);
    }

    [Fact]
    public void OnlyPhysicallyPresentKnownGoodsContributeAndEachTypeContributesOnce()
    {
        var sources = Sources([new("Log", 7), new("Log", 3), new("Plank", 0), new("MysteryGood", 12)]);
        Assert.Equal(2, sources.Length); // One body and the present Log material.
        Assert.Equal(4, PackedCell.Fuel(Cell(sources)));
        Assert.Equal(1, PackedCell.Flammability(Cell(sources)));
    }

    [Fact]
    public void UnknownStorageDoesNotReceiveFallbackWoodFuel()
    {
        var sources = TimberbornStorageMaterialImport.CreateSources("UncataloguedWarehouse", 23,
            [new(0, 0, 0)], []).ToArray();
        Assert.Equal(0, PackedCell.Fuel(Cell(sources)));
        Assert.Equal(0, PackedCell.Flammability(Cell(sources)));
        Assert.Equal(WildfireMaterialClass.Unknown,
            Assert.Single(new TimberbornFireCellMapper().CreateMaterialFields(Grid, sources)).State.MaterialClass);
    }

    private static TimberbornCellSource[] Sources(TimberbornStoredGoodStack[] stock) =>
        TimberbornStorageMaterialImport.CreateSources("SmallWarehouse.IronTeeth", 23, [new(0, 0, 0)], stock).ToArray();
    private static ushort Cell(TimberbornCellSource[] sources) =>
        Assert.Single(new TimberbornFireCellMapper().CreateMappedCells(Grid, sources)).PackedCell;
}
