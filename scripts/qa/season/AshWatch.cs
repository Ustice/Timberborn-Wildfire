using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Use the already working gatherer in the grove colony. Leave its staff and access unchanged.
public sealed class AshWatch(EntityRegistry entities, TemplateNameMapper templates,
    CameraService camera, EntitySelectionService selection)
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "collect-ash"));
    private bool restart;
    private int frames;
    private FertileAshOutput output;
    private AshHarvestExecutor[] workers;
    private AshHarvestPhase last;
    private int stock;
    private bool carried, delivered;

    public void Prepare()
    {
        var flag = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Single(b => b && b.Positioned && !b.IsPreview && b.IsFinished &&
                b.GetComponent<TemplateSpec>().TemplateName == "GathererFlag.IronTeeth" &&
                b.Coordinates == new Vector3Int(59, 65, 16));
        if (flag.GetComponent<PausableBuilding>().Paused) throw new InvalidDataException("Flag paused");
        var ash = templates.GetTemplate(TimberbornFireRuntime.FertileAshFieldGatherableTemplateName)
            .Blueprint.Specs.OfType<GatherableSpec>().Single();
        var choice = flag.GetComponent<GatherablePrioritizer>();
        restart = File.ReadAllText(Path.Combine(GroveDrill.Directory, "collect-ash")) == "return";
        if (!restart) choice.PrioritizeGatherable(ash);
        if (choice.PrioritizedGatherable != ash) throw new InvalidDataException("Ash priority unavailable");
        output = flag.GetComponent<FertileAshOutput>();
        workers = entities.Entities.Select(e => e.GetComponent<AshHarvestExecutor>()).Where(w => w).ToArray();
        camera.RestoreState(new CameraState(new Vector3(59.5f, 16, 65.5f), .4f, 8, 60));
        selection.Select(flag);
        Debug.Log($"ASH selected workers={workers.Length} stored={output.Inventory.AmountInStock("FertileAsh")}");
    }

    public void Sample(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (delivered && restart)
        {
            if (++frames == 14) ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, "returned.png"));
            if (frames == 28) { Debug.Log("ASH returned after reload"); quit(); }
            return;
        }
        var worker = workers.SingleOrDefault(w => w && w.Phase != AshHarvestPhase.Idle);
        var phase = worker ? worker.Phase : AshHarvestPhase.Idle;
        int count = output.Inventory.AmountInStock("FertileAsh");
        if (phase == last && count == stock) return;
        Debug.Log($"ASH phase={phase} stored={count}");
        last = phase;
        stock = count;
        if (phase == AshHarvestPhase.Returning && !carried)
        {
            carried = true;
            checkpoint("carrying");
            speed.ChangeSpeed(3);
        }
        if (stock > 0 && !delivered)
        {
            delivered = true;
            checkpoint("delivered");
            if (!restart) speed.ChangeSpeed(3);
        }
    }
}
