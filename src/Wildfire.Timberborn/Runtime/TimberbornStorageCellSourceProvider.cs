using Timberborn.EntitySystem;
using Timberborn.GoodStackSystem;
using Timberborn.SimpleOutputBuildings;
using Timberborn.Stockpiles;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed class TimberbornStorageCellSourceProvider : ITimberbornWorldCellSourceProvider
{
    private readonly EntityRegistry _entityRegistry;
    private readonly TimberbornResourceAdapter _resourceAdapter = new();

    public TimberbornStorageCellSourceProvider(EntityRegistry entityRegistry)
    {
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
    }

    public TimberbornWorldCellImportProviderResult Import(FireGrid grid)
    {
        TimberbornCellSource[] stockpileSources = TimberbornEntityComponentCells.ComponentBlockObjects<Stockpile>(_entityRegistry)
            .Where(static item => item.BlockObject.Positioned && !item.BlockObject.IsPreview)
            .SelectMany((item, index) => TimberbornStorageMaterialImport.CreateSources(
                item.BlockObject.Name,
                checked((uint)index + 1u),
                TimberbornEntityComponentCells.OccupiedCoordinates(item.BlockObject)
                    .Where(cell => TimberbornEntityComponentCells.IsInsideGrid(cell, grid))
                    .Select(cell => new TimberbornCellCoordinates(cell.x, cell.y, cell.z)),
                item.Component.Inventory.Stock.Select(good => new TimberbornStoredGoodStack(good.GoodId, good.Amount))))
            .ToArray();
        TimberbornCellSource[] outputInventorySources =
            TimberbornEntityComponentCells.ComponentsWithBlockObject<SimpleOutputInventory>(_entityRegistry)
                .SelectMany((inventory, inventoryIndex) => inventory.Inventory.Stock
                    .Where(static good => good.Amount > 0)
                    .Select(static good => good.GoodId)
                    .Distinct(StringComparer.Ordinal)
                    .SelectMany(goodId => TimberbornEntityComponentCells.OccupiedCoordinates(inventory)
                        .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
                        .Select(coordinates => _resourceAdapter.CreateStockpileResourceSource(
                            coordinates.x,
                            coordinates.y,
                            coordinates.z,
                            goodId,
                            checked((uint)stockpileSources.Length + (uint)inventoryIndex + 1u)))))
                .ToArray();
        TimberbornCellSource[] recoverableGoodStackSources =
            TimberbornEntityComponentCells.ComponentBlockObjects<GoodStack>(_entityRegistry)
                .SelectMany((goodStack, goodStackIndex) => goodStack.Component.Inventory.Stock
                    .Where(static good => good.Amount > 0)
                    .Select(static good => good.GoodId)
                    .Distinct(StringComparer.Ordinal)
                    .SelectMany(goodId => TimberbornEntityComponentCells.OccupiedCoordinates(goodStack.BlockObject)
                        .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
                        .Select(coordinates => _resourceAdapter.CreateStockpileResourceSource(
                            coordinates.x,
                            coordinates.y,
                            coordinates.z,
                            goodId,
                            checked((uint)stockpileSources.Length +
                                (uint)outputInventorySources.Length +
                                (uint)goodStackIndex +
                                1u)))))
                .ToArray();

        return new TimberbornWorldCellImportProviderResult(
            "storage",
            stockpileSources
                .Concat(outputInventorySources)
                .Concat(recoverableGoodStackSources)
                .ToArray());
    }
}

