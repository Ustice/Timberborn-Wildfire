using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using Timberborn.Workshops;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Optional UI pass on the pinned Folktails settlement. Freeze the fire clock
// while testing whether the player can suppress a warning by pausing work.
public sealed class SparkWatch(EntityRegistry entities, EntitySelectionService selection,
    CameraService camera, FireConditionFragment panel, ILoc loc)
{
    private bool active = File.Exists(Path.Combine(GroveDrill.Directory, "spark-watch"));
    private int frame;
    private BlockObject selected;

    private void Select(string template, int x, int y, Action prepare = null)
    {
        selected = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Single(b => b && b.Positioned && !b.IsPreview && b.Coordinates.x == x && b.Coordinates.y == y &&
                b.GetComponent<TemplateSpec>().TemplateName == template);
        prepare?.Invoke();
        selection.Select(selected);
        camera.RestoreState(new CameraState(new Vector3(x, selected.Coordinates.z, y), -2.8f, 9, 48));
    }

    private T Read<T>(string name) => (T)typeof(FireConditionFragment)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);

    private void Capture(string tag, string expected = null)
    {
        var visible = Read<VisualElement>("_panel").resolvedStyle.display == DisplayStyle.Flex;
        var hint = Read<Label>("_spark");
        string label = visible && hint.resolvedStyle.display == DisplayStyle.Flex ? hint.text : "hidden";
        Debug.Log($"SPARK {tag} {selected.Coordinates} {label}");
        if (Read<BlockObject>("_block") != selected ||
            label != (expected == null ? "hidden" : loc.T("Wildfire.Spark." + expected)))
            throw new InvalidDataException($"Unexpected spark advice at {tag}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"spark-{tag}.png"));
    }

    // Temporarily make space for one batch in two full output inventories.
    // Restore before the next simulation tick, without touching any source file.
    private void Output(string good, int amount)
    {
        var machine = selected.GetComponent<Manufactory>();
        var stock = machine.Inventory;
        var count = new GoodAmount(good, Math.Abs(amount));
        if (amount < 0) stock.TakeExisting(count); else stock.GiveExisting(count);
        Debug.Log($"SPARK_OUTPUT {good} stock={stock.AmountInStock(good)} ready={machine.IsReadyToProduce}");
    }

    public bool Observe(SpeedManager speed)
    {
        if (!active) return false;
        switch (++frame)
        {
            case 1: speed.ChangeSpeed(0); Select("Oak", 83, 95); break;
            case 13: Capture("dead", "Dead"); break;
            case 16: Select("Pine", 55, 82); break;
            case 28: Capture("living"); break;
            case 31: Select("Carrot", 77, 51); break;
            case 43: Capture("carrot"); break;
            case 46: Select("Lodge.Folktails", 88, 65); break;
            case 58: Capture("lodge"); break;
            case 61: Select("Grill.Folktails", 60, 52, () => Output("GrilledPotato", -4)); break;
            case 73: Capture("grill", "Wet"); break;
            case 76: Output("GrilledPotato", 4); Select("Smelter.Folktails", 30, 37); break;
            case 88: Capture("smelter", "Idle"); break;
            case 91: Select("Bakery.Folktails", 49, 42, () => Output("Bread", -5)); break;
            case 103: Capture("bakery", "Workshop"); break;
            case 106: selected.GetComponent<PausableBuilding>().Pause(); break;
            case 118: Capture("paused", "Idle"); break;
            case 121: selected.GetComponent<PausableBuilding>().Resume(); break;
            case 133: Capture("resumed", "Idle"); break;
            case 136:
                Output("Bread", 5);
                selection.Unselect();
                Debug.Log("SPARK complete");
                active = false;
                speed.ChangeSpeed(1);
                return false;
        }
        return true;
    }
}
