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
using Timberborn.SelectionSystem;
using UnityEngine;
using UnityEngine.UIElements;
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

    private VisualElement interfaceRoot;
    private int remaining = 3;
    private int stable;

    internal void Attach(VisualElement root)
    {
        if (File.Exists(Path.Combine(GroveDrill.Directory, "foam-panel"))) interfaceRoot = root;
    }

    // Select once, then follow the same worker across both commitments.
    // Wait for the native panel to update before reading either label.
    private void ObservePanel(EntitySelectionService selection, WardenEquipment equipment, WardenPhase phase)
    {
        if (remaining == -1)
        {
            selection.Unselect();
            interfaceRoot = null;
            return;
        }
        bool fitted = (bool)primed.GetValue(equipment);
        if (remaining == 3)
        {
            if (!fitted || phase != WardenPhase.Approaching) return;
            selection.Select(equipment.GetComponent<EntityComponent>());
            remaining = 2;
            return;
        }
        if (selection.SelectedObject?.GetComponent<WardenEquipment>() != equipment)
            throw new InvalidDataException("Lost the selected Warden");
        int shots = !equipment.Loaded ? 0 : fitted ? 2 : 1;
        if (shots != remaining || ++stable < 4) return;
        var duty = interfaceRoot.Q<Label>("WildfireBrigadeDuty");
        var cargo = interfaceRoot.Q<Label>("GoodCarrierFragment");
        if (duty?.panel == null || duty.worldBound.width <= 0 || duty.parent.resolvedStyle.display != DisplayStyle.Flex ||
            cargo == null || cargo.resolvedStyle.visibility != Visibility.Hidden || cargo.resolvedStyle.position != Position.Absolute)
            throw new InvalidDataException("Warden tank or cargo line is out of sync");
        Debug.Log($"FOAM_PANEL worker={equipment.GetComponent<EntityComponent>().EntityId} shots={shots} duty={duty.text}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"tank-{shots}.png"));
        remaining--;
        stable = 0;
    }

    internal void Observe(WardenStation station, Action<string> save, EntitySelectionService selection)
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
        if (interfaceRoot != null) ObservePanel(selection, equipment, executor.Phase);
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
