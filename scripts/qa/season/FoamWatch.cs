using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.Goods;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.PrioritySystem;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.Ash;
using Timberborn.TemplateSystem;
using Timberborn.Workshops;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

internal sealed class FoamWatch
{
    private bool filled, spent, captured;
    private readonly PropertyInfo primed = typeof(WardenEquipment).GetProperty("Primed",
        BindingFlags.NonPublic | BindingFlags.Instance);

    private Manufactory machine;
    private FertileAshOutput flag;
    private string last;
    private bool supplied, produced, delivered;
    private const string Ash = "ContaminatedAsh";

    internal void Prepare(WardenStation station, TemplateNameMapper templates, RecipeSpecService catalog,
        EntityRegistry entities, DistrictWatch district)
    {
        var recipes = templates.GetTemplate("GreaseFactory.IronTeeth").Blueprint.Specs.OfType<ManufactorySpec>()
            .Single().ProductionRecipeIds;
        if (!recipes.Contains("Grease") || !recipes.Contains(WardenStation.FoamId))
            throw new InvalidDataException("Missing Grease Factory recipe");
        if (File.Exists(Path.Combine(GroveDrill.Directory, "foam-batch")))
        {
            district.AddGreaseFactory();
            var wheel = entities.Entities.Single(e => e.GetComponent<TemplateSpec>()?.TemplateName == "LargePowerWheel.IronTeeth");
            wheel.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            machine = entities.Entities.Select(e => e.GetComponent<Manufactory>())
                .Single(m => m && m.GetComponent<ManufactorySpec>().ProductionRecipeIds.Contains(WardenStation.FoamId));
            machine.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            machine.SetRecipe(catalog.GetRecipe(WardenStation.FoamId));
            flag = entities.Entities.Select(e => e.GetComponent<FertileAshOutput>())
                .Single(f => f && f.GetComponent<BlockObject>().Coordinates == new Vector3Int(61, 65, 16));
            flag.Inventory.GiveExisting(new GoodAmount(Ash, 10));
            Debug.Log("FOAM ash=10");
            return;
        }
        station.Inventory.GiveExisting(new GoodAmount(WardenStation.FoamId, 1));
        Debug.Log("FOAM supplied=1");
    }

    internal void Observe(WardenStation station, Action<string> save)
    {
        if (machine)
        {
            var stock = machine.Inventory;
            int units = stock.AmountInStock(WardenStation.FoamId);
            int stored = station.Inventory.AmountInStock(WardenStation.FoamId);
            var line = $"flag={flag.Inventory.AmountInStock(Ash)} ash={stock.AmountInStock(Ash)} water={stock.AmountInStock("Water")} " +
                $"workers={machine.GetComponent<Workplace>().NumberOfAssignedWorkers} made={units} badwater={stock.AmountInStock("Badwater")} stored={stored}";
            if (last != line) Debug.Log("FOAM_WORK " + (last = line));
            if (!supplied && stock.AmountInStock(Ash) == 10) { supplied = true; save("received"); }
            if (!produced && units > 0) { produced = true; save("separated"); }
            if (!delivered && stored > 0) { delivered = true; save("stocked"); }
        }
        var worker = station.Workplace.AssignedWorkers.FirstOrDefault();
        if (!worker) return;
        var equipment = worker.GetComponent<WardenEquipment>();
        var executor = worker.GetComponent<WardenExecutor>();
        if (!filled && executor.Phase == WardenPhase.Approaching && (bool)primed.GetValue(equipment))
        {
            filled = true;
            save("primed");
        }
        if (!spent && executor.Phase == WardenPhase.Retargeting)
        {
            spent = true;
            save("second");
        }
        if (!spent || captured) return;
        var bubbles = GameObject.Find("Wildfire.WardenFoam");
        if (!bubbles) return;
        var visible = bubbles.GetComponentsInChildren<SpriteRenderer>()
            .Count(r => r.sprite && r.enabled && r.transform.localScale.x > .08f);
        if (visible < 6) return;
        Debug.Log($"FOAM bubbles={visible}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "foam.png"));
        captured = true;
    }
}
