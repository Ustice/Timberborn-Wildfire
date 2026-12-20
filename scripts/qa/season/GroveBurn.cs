using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.CoreUI;
using UnityEngine.UIElements;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Tools;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

// Private copies use either the Iron Teeth grove or a second Folktails hillside call.
// Production owns the preview, revalidation, spark queue and field changes.
public sealed class GroveBurn(EntityRegistry entities, PlannedBurnService orders, SpeedManager speed, PanelStack panels)
{
    private static readonly Vector3Int[] Trees = {
        new(63, 54, 16), new(64, 54, 16), new(65, 54, 16), new(64, 55, 16), new(65, 55, 16)
    };
    private int? due = File.Exists(Path.Combine(GroveDrill.Directory, "foam-batch"))
        ? int.Parse(File.ReadAllText(Path.Combine(GroveDrill.Directory, "foam-batch"))) - 1
        : File.Exists(Path.Combine(GroveDrill.Directory, "grove-burn"))
        ? (File.Exists(Path.Combine(GroveDrill.Directory, "season-clock")) ? 198 : 596)
        : null;
    // Split the same five trees into two independent orders on a normal-clock copy.
    private readonly bool split = File.Exists(Path.Combine(GroveDrill.Directory, "repeat-grove"));
    private bool first = true;
    private readonly bool showReview = File.Exists(Path.Combine(GroveDrill.Directory, "review-grove"));
    private DialogBox dialog;
    private int frame;

    public void Observe(long tick, long? nextPine)
    {
        if (nextPine.HasValue && first)
        {
            if (tick < nextPine - 1) return;
            if (tick != nextPine - 1) throw new InvalidDataException("Missed second pine review");
            first = false;
            // The former second tree at (34, 22) can be soaked by the first crew.
            // Keep the second site fixed on dry ground in both timing arms.
            Debug.Log("GROVE_RECALL pine=35,20,4");
            Submit(tick, new[] { new Vector3Int(35, 20, 4) }, "Pine");
            return;
        }
        if (due == null) return;
        if (dialog != null)
        {
            if (tick != due) throw new InvalidDataException("Fire clock advanced during review");
            if (++frame == 12) FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "review.png"));
            if (frame < 15) return;
            dialog.OnUIConfirmed();
            due = null;
            speed.ChangeSpeed(1);
            return;
        }
        // Avoid rendering past the review frame. Ordinary grove runs light on update 125.
        if (tick >= due - 3) speed.ChangeSpeed(1);
        if (tick < due) return;
        if (tick != due) throw new InvalidDataException("Missed the grove review");
        var sites = split ? Trees.Where(p => p.y == (first ? 55 : 54)).ToArray() : Trees;
        Submit(tick, sites, "Oak");
    }

    internal bool BadtideTrial { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "badtide-burn"));
    private long? loadedAt;
    private int checkpoint;
    private float deadline;
    private long nextCheck = 150;

    internal void ObserveBadtide(CameraService camera, FireSafetyField field, Action<string> save, Action quit)
    {
        long revision = field.Revision;
        if (loadedAt is null)
        {
            save("opening");
            camera.RestoreState(new CameraState(new Vector3(12.5f, 12f, 108.5f), -2.8f, 9, 52));
            loadedAt = revision;
            deadline = Time.realtimeSinceStartup + 480;
            speed.ChangeSpeed(3);
            return;
        }
        if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Badtide review stalled");
        long age = revision - loadedAt.Value;
        if (age < 50) return;
        if (checkpoint == 0)
        {
            save("review");
            var plan = Submit(revision, new[] { new Vector3Int(12, 108, 12) }, "Oak");
            if (!plan.TaintedFuel) throw new InvalidDataException("Missing badtide warning");
            Debug.Log("BADTIDE reviewed contaminated oak");
        }
        else if (checkpoint == 1 && age >= 58) save("burning");
        else if (checkpoint == 2 && age >= 74) save("fallout");
        else if (checkpoint == 3 && age >= 130) save("deposits");
        else if (checkpoint == 4 && age >= nextCheck)
        {
            nextCheck = age + 20;
            var data = IncidentWatch.ReadField(field);
            ushort root = data.Cells[210444];
            Debug.Log($"BADTIDE age={age} fuel={root & 15} heat={root >> 4 & 15} flame={root >> 13}");
            if (age < 900 && ((root & 0xe0f0) != 0 || (data.TransportFields[210444] & 56) != 0))
                return;
            save("end");
            quit();
            return;
        }
        else return;
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"burn-{checkpoint}.png"));
        checkpoint++;
        speed.ChangeSpeed(3);
    }

    internal PlannedBurn Submit(long tick, Vector3Int[] sites, string template)
    {
        var trees = entities.Entities.Where(e => e.TryGetComponent(out BlockObject b) &&
            b.Positioned && !b.IsPreview && sites.Contains(b.Coordinates) &&
            e.GetComponent<TemplateSpec>().TemplateName == template).Select(e => e.EntityId).ToArray();
        if (trees.Length != sites.Length) throw new InvalidDataException("The target trees changed");
        var plan = (PlannedBurn)Method("Inspect").Invoke(orders, new object[] { trees });
        if (plan == null || plan.Sites.Length != sites.Length) throw new InvalidDataException("Incomplete burn plan");
        if (showReview)
        {
            speed.ChangeSpeed(0);
            var blocks = trees.Select(id => entities.GetEntity(id).GetComponent<BlockObject>()).ToArray();
            dialog = OpenReview(blocks);
            var text = string.Join(" ", dialog.GetPanel().Query<Label>().ToList().Select(label => label.text));
            Debug.Log($"GROVE_REVIEW nearby={plan.Plants.Crops.Nearby} downwind={plan.Plants.Crops.Downwind} trees={plan.Plants.Trees.Nearby} treesDownwind={plan.Plants.Trees.Downwind} tainted={plan.TaintedFuel} " +
                text.Replace("\n", " | "));
            var stations = entities.Entities.Select(e => e.GetComponent<WardenStation>())
                .Where(s => s && s.Operational && s.Access.Accesses.Count > 0).ToArray();
            int outside = sites.Count(p => !stations.Any(s =>
                Vector3.Distance(new Vector3(p.x + .5f, p.z, p.y + .5f), s.Access.Accesses[0]) <= WardenTargetSelector.ResponseRange));
            if (!text.Contains("Ignition points: 5") || !text.Contains("Outside response range: " + outside))
                throw new InvalidDataException("Review disagreed with the Warden entrances");
        }
        else
        {
            Method("Confirm").Invoke(orders, new object[] { trees, plan });
            due = split && first ? due + 40 : null;
            first = false;
        }
        Debug.Log($"GROVE tick={tick} sites={string.Join(",", plan.Sites.Select(s => s.Cell))} exposed={plan.BorderTiles} downwind={plan.DownwindTiles} overhead={plan.OverheadTiles}");
        return plan;
    }

    internal DialogBox OpenReview(params BlockObject[] blocks)
    {
        Method("Review").Invoke(orders, new object[] { blocks });
        var top = typeof(PanelStack).GetProperty("TopPanel", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(panels);
        return (DialogBox)top.GetType().GetProperty("PanelController").GetValue(top);
    }

    private static MethodInfo Method(string name) =>
        typeof(PlannedBurnService).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(name);
}
