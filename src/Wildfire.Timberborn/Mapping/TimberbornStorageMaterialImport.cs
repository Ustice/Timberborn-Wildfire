using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

internal static class TimberbornStorageMaterialImport
{
    internal static IEnumerable<TimberbornCellSource> CreateSources(string specId, uint targetId,
        IEnumerable<TimberbornCellCoordinates> footprint, IEnumerable<TimberbornStoredGoodStack> stock)
    {
        var buildings = new TimberbornBuildingAdapter();
        var resources = new TimberbornResourceAdapter();
        var body = TimberbornBurnableCatalog.Default.Lookup(specId);
        var goods = stock.Where(good => good.Amount > 0)
            .Select(good => good.ResourceId).Distinct(StringComparer.Ordinal)
            .Where(good => resources.LookupFuelProfile(good).Known).ToArray();
        foreach (var cell in footprint)
        {
            // A storage filter describes allowed goods, not physical stock. Empty warehouses
            // still have their constructed body; unknown profiles never invent a wooden body.
            yield return buildings.CreateSource(cell.X, cell.Y, cell.Z,
                body.FuelValue, body.Flammability, TimberbornBuildingMaterialKind.WoodLike, targetId) with
            {
                MaterialClass = body.Known ? WildfireMaterialClass.Storage : WildfireMaterialClass.Unknown,
            };
            foreach (var good in goods)
                yield return resources.CreateStockpileResourceSource(cell.X, cell.Y, cell.Z, good, targetId);
        }
    }
}
