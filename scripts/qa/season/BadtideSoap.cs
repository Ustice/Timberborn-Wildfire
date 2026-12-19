using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.Goods;
using Timberborn.PrioritySystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using Timberborn.Workshops;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Soap;

namespace Wildfire.Research;

// Only the workstation layout and player orders are staged. The settlement
// supplies its own seeds, power, water, labor and fuel for the entire batch.
public sealed class BadtideSoap(EntityRegistry entities, TemplateNameMapper templates, RecipeSpecService recipes,
    DistrictWatch district, GroveBurn burn, SpeedManager speed)
{
    internal bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "badtide-soap"));
    private const string Ash = "ContaminatedAsh", Oil = "WildfireSunflowerOil";
    private FertileAshOutput flag;
    private Manufactory shop, mill;
    private long previous = -1;
    private bool ordered, gathered, supplied, milled;
    private float deadline;

    private void Prepare()
    {
        flag = district.AddByRoad("GathererFlag.Folktails", new Vector3Int(39, 68, 5)).GetComponent<FertileAshOutput>();
        var tainted = templates.GetTemplate("ContaminatedAshField").Blueprint.Specs.OfType<GatherableSpec>().Single();
        flag.GetComponent<GatherablePrioritizer>().PrioritizeGatherable(tainted);
        shop = district.AddByRoad("Herbalist.Folktails", new Vector3Int(56, 74, 5)).GetComponent<Manufactory>();
        shop.SetRecipe(recipes.GetRecipe(SoapDish.Id));
        mill = entities.Entities.Select(e => e.GetComponent<Manufactory>()).Single(m => m &&
            m.GetComponent<BlockObject>().Coordinates == new Vector3Int(50, 38, 5));
        mill.SetRecipe(recipes.GetRecipe(Oil));
        foreach (var post in new[] { flag.GetComponent<WorkplacePriority>(), shop.GetComponent<WorkplacePriority>(),
                                     mill.GetComponent<WorkplacePriority>() })
            post.SetPriority(Priority.VeryHigh);
    }

    internal void Observe(long revision, Action<string> save, Action quit)
    {
        if (previous == revision) return;
        previous = revision;
        if (flag == null)
        {
            save("opening");
            Prepare();
            deadline = Time.realtimeSinceStartup + 850;
            speed.ChangeSpeed(3);
            return;
        }
        if (!ordered && revision >= 12)
        {
            save("review");
            var plan = burn.Submit(revision, new[] { new Vector3Int(33, 73, 5), new Vector3Int(34, 73, 5) }, "Oak");
            if (!plan.TaintedFuel) throw new InvalidDataException("Expected contaminated burn");
            ordered = true;
            speed.ChangeSpeed(3);
        }
        int stored = flag.Inventory.AmountInStock(Ash), ash = shop.Inventory.AmountInStock(Ash);
        int soap = shop.Inventory.AmountInStock(SoapDish.Id), oil = mill.Inventory.AmountInStock(Oil);
        if (revision % 50 == 0)
            Debug.Log($"BADTIDE_SOAP age={revision} workers={flag.GetComponent<Workplace>().NumberOfAssignedWorkers}/{shop.GetComponent<Workplace>().NumberOfAssignedWorkers}/{mill.GetComponent<Workplace>().NumberOfAssignedWorkers} flag={stored} ash={ash} oil={oil} shopOil={shop.Inventory.AmountInStock(Oil)} water={shop.Inventory.AmountInStock("Water")} bars={soap}");
        if (!milled && oil > 0) { milled = true; save("oil"); }
        else if (!gathered && stored > 0) { gathered = true; save("flag"); }
        else if (!supplied && ash > 0) { supplied = true; save("delivery"); }
        else if (soap > 0 || revision >= 1500 || Time.realtimeSinceStartup > deadline)
        {
            save("end");
            quit();
            return;
        }
        else return;
        speed.ChangeSpeed(3);
    }
}
