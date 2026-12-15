using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.Goods;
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

    internal void Prepare(WardenStation station, TemplateNameMapper templates)
    {
        var recipes = templates.GetTemplate("Centrifuge.IronTeeth").Blueprint.Specs.OfType<ManufactorySpec>()
            .Single().ProductionRecipeIds;
        if (!recipes.Contains("Extract") || !recipes.Contains(WardenStation.FoamId))
            throw new InvalidDataException("Missing centrifuge recipe");
        station.Inventory.GiveExisting(new GoodAmount(WardenStation.FoamId, 1));
        Debug.Log("FOAM supplied=1");
    }

    internal void Observe(WardenStation station, Action<string> save)
    {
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
