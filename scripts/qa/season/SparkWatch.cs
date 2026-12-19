using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.CameraSystem;
using Timberborn.CoreUI;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.Stockpiles;
using Timberborn.TimeSystem;
using Timberborn.Workshops;
using Timberborn.WaterSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Optional UI pass on the pinned Folktails settlement. Freeze the fire clock
// while testing whether the player can suppress a warning by pausing work.
public sealed partial class SparkWatch(EntityRegistry entities, EntitySelectionService selection,
    CameraService camera, FireConditionFragment panel, ILoc loc, IWaterService liquid, StructureRecoveryFragment recovery, RecipeSpecService stockRecipes)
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

    // This path uses the unedited midgame opening. No inventory or settings change.
    private bool stock = File.Exists(Path.Combine(GroveDrill.Directory, "stock-watch"));
    private int stockFrame;

    private DialogBox review;

    public bool InspectStock(GroveBurn burn)
    {
        if (!stock) return false;
        switch (++stockFrame)
        {
            case 1: Select("MediumWarehouse.Folktails", 67, 73); break;
            case 13: CheckStock("resin", Line("Flammable", 200, "PineResin")); break;
            case 16: Select("LargeTank.Folktails", 24, 27); break;
            case 28: CheckStock("badwater", Line("Contaminated", 1200, "Badwater")); break;
            case 31: Select("ExplosivesFactory.Folktails", 34, 24); break;
            case 43:
                CheckStock("mixed", Line("Contaminated", 25, "Badwater"), Line("Explosive", 5, "Explosives"));
                break;
            case 46: Select("LargeTank.Folktails", 80, 59); break;
            case 58: CheckStock("water"); break;
            // Two equally dry wheat plants. Only the first touches the flour warehouse.
            case 61: Select("Wheat", 46, 47); break;
            case 64: review = burn.OpenReview(selected); break;
            case 76: CheckReview("edge", true); break;
            case 79: review.OnUICancelled(); break;
            case 82: Select("Wheat", 46, 48); break;
            case 85: review = burn.OpenReview(selected); break;
            case 97: CheckReview("interior", false); break;
            case 100: review.OnUICancelled(); break;
            case 103:
                review = null;
                selection.Unselect();
                stock = false;
                return false;
        }
        return true;

        string Line(string risk, int count, string id) =>
            loc.T("Wildfire.Stock." + risk, count, loc.T($"Good.{id}.PluralDisplayName"));
    }

    private long? paid;
    private float tankDeadline;
    private bool resumeTank;

    // Single-unit stock on a disposable midgame copy. Only the normal review
    // can start this fire. Pause at the first debit before its heat is applied.
    internal void ObserveTank(SpeedManager speed, GroveBurn burn, long revision, Action<string> save, Action quit)
    {
        const string good = "WildfireSunflowerOil";
        if (++stockFrame == 1)
        {
            tankDeadline = Time.realtimeSinceStartup + 120;
            resumeTank = File.ReadAllText(Path.Combine(GroveDrill.Directory, "tank")) == "resume";
            Select("LargeTank.Folktails", 24, 27);
            return;
        }
        if (Time.realtimeSinceStartup >= tankDeadline) throw new TimeoutException("Tank trial stalled");
        if (stockFrame < 12) return;
        if (stockFrame == 12)
        {
            if (resumeTank)
            {
                CheckStock("empty");
                paid = revision;
                speed.ChangeSpeed(1);
                return;
            }
            CheckStock("oil", loc.T("Wildfire.Stock.OilTank", 1, loc.T("Good." + good + ".DisplayName")));
            save("opening");
        }
        if (!resumeTank && stockFrame <= 32)
        {
            if (stockFrame == 16) review = burn.OpenReview(selected);
            if (stockFrame == 28)
            {
                string text = string.Join("\n", review.GetPanel().Query<Label>().ToList().Select(l => l.text));
                if (!text.Contains(loc.T("Wildfire.Burn.OilTank")) || text.Contains("Wildfire.Burn."))
                    throw new InvalidDataException("Missing tank warning at ignition");
                FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "tank-review.png"));
            }
            if (stockFrame == 32) { review.OnUIConfirmed(); speed.ChangeSpeed(1); }
            return;
        }
        if (paid == null)
        {
            if (revision > 48) throw new InvalidDataException("No tank debit");
            if (selected.GetComponent<Stockpile>().Inventory.AmountInStock(good) != 0) return;
            paid = revision;
            save("paid");
            speed.ChangeSpeed(1);
        }
        if (revision - paid.Value < 4) return;
        CheckStock("cleared");
        save("end");
        Debug.Log("TANK complete");
        quit();
    }

    private void CheckReview(string name, bool expected)
    {
        var text = string.Join("\n", review.GetPanel().Query<Label>().ToList().Select(label => label.text));
        var warning = loc.T("Wildfire.Burn.Explosive");
        if (!text.Contains(loc.T("Wildfire.Burn.Sites", 1, 1)) || text.Contains("Wildfire.Burn.") ||
            text.Contains(warning) != expected)
            throw new InvalidDataException("Wrong burn review at " + name);
        Debug.Log($"STOCK_BURN {name} warning={expected}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"stock-{name}.png"));
    }

    private void CheckStock(string name, params string[] lines)
    {
        var label = Read<Label>("_warning");
        bool visible = Read<VisualElement>("_panel").resolvedStyle.display == DisplayStyle.Flex &&
            label.resolvedStyle.display == DisplayStyle.Flex;
        bool stored = selected.GetComponent<Stockpile>();
        bool workshop = selected.GetComponent<Manufactory>();
        var text = stored ? Hover(Read<VisualElement>("_stockBar")) : workshop ? WorkshopWarnings() :
            visible ? Hover(label) : string.Empty;
        if (visible && (label.text.Contains("Wildfire.") || label.text.Contains("\n") || label.text == text))
            throw new InvalidDataException("Expected compact hazards at " + name);
        if (Read<BlockObject>("_block") != selected || visible != (!stored && !workshop && lines.Length > 0) ||
            text != string.Join("\n", lines) || text.Contains("Wildfire.Stock.") || text.Contains("Good."))
            throw new InvalidDataException("Wrong stock warning at " + name);
        Debug.Log($"STOCK_REVIEW {name} lines={lines.Length}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"stock-{name}.png"));
    }

    private string Hover(VisualElement bar)
    {
        if (bar == null || bar.worldBound.width <= 0)
            throw new InvalidDataException("Missing hazard tooltip target");
        var target = bar.panel.Pick(bar.worldBound.center);
        if (target != bar && (target == null || !bar.Contains(target)))
            throw new InvalidDataException("Hazard details cannot receive a hover");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var registrar = Read<object>("_tips");
        var tooltip = registrar.GetType().GetField("_tooltip", flags).GetValue(registrar);
        using var enter = MouseEnterEvent.GetPooled();
        enter.target = bar;
        bar.SendEvent(enter);
        bool enabled = (bool)tooltip.GetType().GetField("_enabled", flags).GetValue(tooltip);
        var content = (global::Timberborn.TooltipSystem.TooltipContent)tooltip.GetType().GetField("_tooltipContent", flags).GetValue(tooltip);
        using var leave = MouseLeaveEvent.GetPooled();
        leave.target = bar;
        bar.SendEvent(leave);
        return enabled ? content.BaseText : string.Empty;
    }

    // Temporarily make space for one batch in two full output inventories.
    // Restore before the next simulation tick, without touching any source file.
    internal void OpenBakeryOutput()
    {
        Select("Bakery.Folktails", 49, 42, () => Output("Bread", -5));
        selection.Unselect();
    }

    internal void RestoreBakeryOutput() => Output("Bread", 5);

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
                Select("Lodge.Folktails", 90, 60);
                break;
            case 148:
                Capture("mixed");
                var status = Read<Label>("_label");
                if (Read<VisualElement>("_panel").resolvedStyle.display != DisplayStyle.Flex ||
                    status.resolvedStyle.display != DisplayStyle.Flex ||
                    status.text != loc.T("Wildfire.Condition.PartlyWet") || status.text.Contains("Wildfire.Condition."))
                    throw new InvalidDataException("Expected a visible partly wet floor warning");
                Debug.Log($"SPARK floor {status.text}");
                break;
            case 151:
                selection.Unselect();
                Debug.Log("SPARK complete");
                active = false;
                speed.ChangeSpeed(1);
                return false;
        }
        return true;
    }
}
