using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.TemplateSystem;
using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Native inventory events on one selected body. No field tick or worker is required.
internal static class StockWarningBench
{
    internal static void Run()
    {
        var host = new GameObject("Selected storage");
        var watch = new SelectedStockWarnings();
        try
        {
            var entity = Empty<EntityComponent>();
            var paid = Empty<Inventory>();
            var contents = Empty<Inventory>();
            var extra = Empty<Inventory>();
            var site = Empty<ConstructionSite>();
            Bind(host, entity, new TemplateSpec { TemplateName = "Gristmill.Folktails" }, paid, contents, extra, site, new Inventories());
            Set(site, "<Inventory>k__BackingField", paid);
            const string good = "WildfireSunflowerOil";
            var goods = Goods(good);
            ConfigureStorage(paid, goods, good, "Materials", 4);
            ConfigureStorage(contents, goods, good, "Tank", 4);
            ConfigureStorage(extra, goods, good, "Buffer", 4);
            GoodAmount one = new(good, 1);
            paid.GiveExisting(one);
            watch.Watch(entity);
            Require(watch.Read().Length == 0 && !watch.Dirty, "Paid material or empty allowance warned");
            contents.GiveExisting(one);
            Require(watch.Dirty, "Delivery did not invalidate the display");
            Check(1);
            contents.ReserveStock(one);
            Require(contents.UnreservedAmountInStock(good) == 0, "Missing reservation");
            Check(1);
            extra.GiveExisting(one);
            Check(2);
            contents.UnreserveStock(one);
            contents.TakeExisting(one);
            Check(1);
            extra.TakeExisting(one);
            Require(watch.Dirty && watch.Read().Length == 0, "Final pickup left a stale warning");
            paid.TakeExisting(one);
            Require(!watch.Dirty, "Construction stock left a listener");
            watch.Clear();
            contents.GiveExisting(one);
            Require(!watch.Dirty && watch.Read().Length == 0, "Deselected inventory kept updating");
            watch.Watch(entity);
            Check(1);
            Debug.Log("BENCH stock delivery, reservation, two inventories, pickup, paid materials and reselection");

            void Check(int count)
            {
                var row = watch.Read().Single();
                Require(row.GoodId == good && row.Amount == count && row.Key == "Wildfire.Stock.Flammable",
                    "Incorrect warning for physical stock");
            }
        }
        finally
        {
            watch.Clear();
            UnityEngine.Object.DestroyImmediate(host);
        }
    }
}
