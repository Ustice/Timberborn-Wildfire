using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Research;

// Follow the replacement kohlrabi on the cell where the gatherer collected ash.
public sealed class CropWatch(EntityRegistry entities, EntitySelectionService selection, CameraService camera,
    TimberbornFertilizeDesignationService orders, FertilizerDesignationFragment panel)
{
    private const int Cell = 268867;
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private readonly string mode = File.Exists(FileAt("crop")) ? File.ReadAllText(FileAt("crop")) : null;
    private bool Restarting => mode is "restart" or "cancel";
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
        var plant = Find("Kohlrabi", 67, 52);
        if (!plant.GetComponent<Growable>().GrowthInProgress) throw new InvalidDataException("Missing new crop");
        output = Find("GathererFlag.IronTeeth", 59, 65).GetComponent<FertileAshOutput>();
        satchels = entities.Entities.Select(e => e.GetComponent<FertilizerSatchel>()).Where(s => s).ToArray();
        if (Restarting && !orders.HasFertilizeDesignation(Cell))
            throw new InvalidDataException("Pending order missing on restart");
        if (orders.FertilizeDesignationCount != (Restarting ? 1 : 0)) throw new InvalidDataException("Unexpected pending orders");
        if (mode == "mark") orders.AddFertilizeDesignation(Cell);
        camera.RestoreState(new CameraState(new Vector3(67.5f, 16, 52.5f), .4f, 7, 59));
        selection.Select(plant);
    }

    public bool Sample(Action<string> checkpoint, SpeedManager speed, Action quit, long revision)
    {
        if (++frame == 15) ScreenCapture.CaptureScreenshot(FileAt("plant.png"));
        if (finishFrame != 0)
        {
            if (frame == finishFrame) ScreenCapture.CaptureScreenshot(FileAt("result.png"));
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
            speed.ChangeSpeed(3);
        }
        int cargo = satchels.Count(s => s && s.Loaded);
        bool pending = orders.HasFertilizeDesignation(Cell);
        string state = $"pending={pending} stock={output.Inventory.AmountInStock("FertileAsh")} cargo={cargo}";
        if (state != last) { Debug.Log($"CROP {state}"); last = state; }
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
        if (!pending && mode == "mark" && !applied)
        {
            applied = true;
            checkpoint("applied");
            speed.ChangeSpeed(3);
        }
        return false;
    }
}
