using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.Navigation;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Tools;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Follow the replacement kohlrabi on the cell where the gatherer collected ash.
public sealed class CropWatch(EntityRegistry entities, EntitySelectionService selection, CameraService camera,
    TimberbornFertilizeDesignationService orders, FertilizerDesignationFragment panel, INavigationService navigation,
    TimberbornFireRuntime runtime, IDayNightCycle clock, TimberbornFertilizeTool tool,
    FireSafetyField field, FertilizerWorkplaceFragment workplacePanel, IBlockService blocks)
{
    private const int Cell = 268867;
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private readonly string mode = File.Exists(FileAt("crop")) ? File.ReadAllText(FileAt("crop")) : null;
    private bool Restarting => mode is "restart" or "cancel" or "resume" or "drift-resume";
    private SmokeDelivery delivery;
    private FertilizerBrushTrial brush;
    private string lastLabel;
    private int panelNumber;
    private bool Marked => mode is "mark" or "harvest" or "food" || delivery != null;
    private bool FollowHarvest => mode is "harvest" or "harvest-control" or "food" or "food-control";
    private FoodWatch food;
    private FarmPlots plots;
    private SatchelReturn recovery;
    private SowingWatch sowing;
    internal void Finish() => food?.Stop();
    private Growable original;
    private bool ripe, removed;
    public bool Active => mode != null;
    private FertilizerSatchel[] satchels;
    private FertileAshOutput output;
    private bool carried, applied;
    private int frame, finishFrame;
    private string last;

    private BlockObject Find(string template, int x, int y) => entities.Entities.Select(e => e.GetComponent<BlockObject>())
        .Single(b => b && b.Positioned && !b.IsPreview && b.Coordinates == new Vector3Int(x, y, 16) &&
            b.GetComponent<TemplateSpec>().TemplateName == template);

    public void Prepare()
    {
        if (mode is "sowing" or "sowing-resume" or "sowing-repaint" or "sowing-cancelled")
        {
            sowing = new SowingWatch(entities, blocks, orders, mode);
            return;
        }
        if (mode is "satchel-return" or "satchel-blocked")
        {
            recovery = new SatchelReturn(entities, Find("MediumWarehouse.IronTeeth", 61, 69), mode == "satchel-blocked");
            return;
        }
        if (mode is "food" or "food-control" or "plots" or "plots-control")
        {
            food = new FoodWatch(clock);
            food.Start(entities);
        }
        if (mode is "plots" or "plots-control")
        {
            plots = new FarmPlots(clock, orders, Find, mode == "plots");
            selection.Select(Find("FarmHouse.IronTeeth", 62, 71));
            camera.RestoreState(new CameraState(new Vector3(63, 16, 70), .49f, 5, 60));
            return;
        }
        var plant = Find("Kohlrabi", 67, 52);
        original = plant.GetComponent<Growable>();
        if (!original.GrowthInProgress) throw new InvalidDataException("Missing new crop");
        output = Find("GathererFlag.IronTeeth", 59, 65).GetComponent<FertileAshOutput>();
        satchels = entities.Entities.Select(e => e.GetComponent<FertilizerSatchel>()).Where(s => s).ToArray();
        if (Restarting && !orders.HasFertilizeDesignation(Cell))
            throw new InvalidDataException("Pending order missing on restart");
        if (orders.FertilizeDesignationCount != (Restarting ? 1 : 0)) throw new InvalidDataException("Unexpected pending orders");
        if (SmokeDelivery.Supports(mode)) delivery = new SmokeDelivery(runtime, mode);
        if (Marked && !Restarting) orders.AddFertilizeDesignation(Cell);
        camera.RestoreState(new CameraState(new Vector3(67.5f, 16, 52.5f), .4f, 7, 59));
        selection.Select(plant);
    }

    public bool Sample(Action<string> checkpoint, SpeedManager speed, Action quit, long revision)
    {
        if (sowing != null)
        {
            sowing.Observe(field, checkpoint, speed, quit);
            return true;
        }
        if (recovery != null)
        {
            recovery.Observe(checkpoint, speed, quit, revision);
            return true;
        }
        if (plots != null)
        {
            plots.Observe(checkpoint, speed, field, workplacePanel);
            return false;
        }
        if (mode == "brush")
        {
            brush ??= new FertilizerBrushTrial(tool, orders, Find);
            brush.Observe(++frame, checkpoint, quit);
            return true;
        }
        if (mode == "route")
        {
            new SmokeRoute(navigation).Run();
            checkpoint("after-route");
            quit();
            return true;
        }
        if (++frame == 15) FrameWatch.Screenshot(FileAt("plant.png"));
        if (finishFrame != 0)
        {
            if (frame == finishFrame) FrameWatch.Screenshot(FileAt("result.png"));
            if (frame == finishFrame + 10) { Debug.Log("CROP restart observed"); quit(); }
            return true;
        }
        if (frame == 20 && mode == "cancel")
        {
            typeof(FertilizerDesignationFragment).GetMethod("Cancel", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(panel, null);
            if (orders.HasFertilizeDesignation(Cell)) throw new InvalidDataException("Cancellation failed");
        }
        if (frame < 23) return true;
        if (frame == 23)
        {
            checkpoint("selected");
            speed.ChangeSpeed(delivery == null ? 3 : 1);
        }
        if (FollowHarvest && !removed)
        {
            if (!original || !original.GetComponent<BlockObject>().Positioned)
            {
                if (!ripe) throw new InvalidDataException("Plant disappeared before ripening");
                removed = true;
                checkpoint("removed");
                speed.ChangeSpeed(3);
            }
            else if (!ripe && original.IsGrown)
            {
                ripe = true;
                checkpoint("ripe");
                speed.ChangeSpeed(3);
            }
        }
        int cargo = satchels.Count(s => s && s.Loaded);
        bool pending = orders.HasFertilizeDesignation(Cell) &&
            (IncidentWatch.ReadField(field).TransportFields[Cell] >> 9 & 63) != 1;
        string state = $"pending={pending} stock={output.Inventory.AmountInStock("FertileAsh")} cargo={cargo}";
        if (state != last) { Debug.Log($"CROP {state}"); last = state; }
        if (delivery != null)
        {
            if (pending) ObserveDeliveryPanel(revision);
            return delivery.Observe(satchels, pending, revision, checkpoint, speed, quit);
        }
        if (Restarting && (mode == "restart" && !pending || revision >= 96))
        {
            checkpoint("result");
            finishFrame = frame + 15;
            return true;
        }
        if (cargo == 1 && !carried && !Restarting)
        {
            carried = true;
            checkpoint("satchel");
            speed.ChangeSpeed(3);
        }
        if (!pending && Marked && !applied)
        {
            applied = true;
            checkpoint("applied");
            speed.ChangeSpeed(3);
        }
        return false;
    }

    private void ObserveDeliveryPanel(long revision)
    {
        var label = (UnityEngine.UIElements.Label)typeof(FertilizerDesignationFragment)
            .GetField("_delivery", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
        if (label.panel == null || label.text == lastLabel) return;
        lastLabel = label.text;
        Debug.Log($"FARM_PANEL {revision} {lastLabel}");
        FrameWatch.Screenshot(FileAt($"order-{++panelNumber}.png"));
    }
}
