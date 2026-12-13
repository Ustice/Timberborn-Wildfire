using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.CoreUI;
using UnityEngine.UIElements;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Research;

// Equivalent to accepting the preview for the five dry oaks beside the path.
// Production owns the preview, revalidation, spark queue and field changes.
public sealed class GroveBurn(EntityRegistry entities, PlannedBurnService orders, SpeedManager speed, PanelStack panels)
{
    private static readonly Vector3Int[] Trees = {
        new(63, 54, 16), new(64, 54, 16), new(65, 54, 16), new(64, 55, 16), new(65, 55, 16)
    };
    private readonly int? due = File.Exists(Path.Combine(GroveDrill.Directory, "grove-burn"))
        ? (File.Exists(Path.Combine(GroveDrill.Directory, "season-clock")) ? 198 : 596)
        : null;
    private bool submitted;
    private readonly bool showReview = File.Exists(Path.Combine(GroveDrill.Directory, "review-grove"));
    private DialogBox dialog;
    private int frame;

    public void Observe(long tick)
    {
        if (submitted || due == null) return;
        if (dialog != null)
        {
            if (tick != due) throw new InvalidDataException("Fire clock advanced during review");
            if (++frame == 12) ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, "review.png"));
            if (frame < 15) return;
            dialog.OnUIConfirmed();
            submitted = true;
            speed.ChangeSpeed(1);
            return;
        }
        // Avoid rendering past the review frame. Both clocks light on update 125.
        if (tick >= due - 3) speed.ChangeSpeed(1);
        if (tick < due) return;
        if (tick != due) throw new InvalidDataException("Missed the grove review");
        var trees = entities.Entities.Where(e => e.TryGetComponent(out BlockObject b) &&
            b.Positioned && !b.IsPreview && Trees.Contains(b.Coordinates) &&
            e.GetComponent<TemplateSpec>().TemplateName == "Oak").Select(e => e.EntityId).ToArray();
        if (trees.Length != Trees.Length) throw new InvalidDataException("The five oaks changed");
        var plan = (PlannedBurn)Method("Inspect").Invoke(orders, new object[] { trees, true });
        if (plan == null || plan.Sites.Length != Trees.Length) throw new InvalidDataException("Incomplete burn plan");
        if (showReview)
        {
            speed.ChangeSpeed(0);
            var blocks = trees.Select(id => entities.GetEntity(id).GetComponent<BlockObject>()).ToArray();
            Method("Review").Invoke(orders, new object[] { blocks });
            var top = typeof(PanelStack).GetProperty("TopPanel", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(panels);
            dialog = (DialogBox)top.GetType().GetProperty("PanelController").GetValue(top);
            var text = string.Join(" ", dialog.GetPanel().Query<Label>().ToList().Select(label => label.text));
            Debug.Log($"GROVE_REVIEW nearby={plan.Plants.Crops.Nearby} downwind={plan.Plants.Crops.Downwind} trees={plan.Plants.Trees.Nearby} treesDownwind={plan.Plants.Trees.Downwind} tainted={plan.TaintedFuel} " +
                text.Replace("\n", " | "));
            if (!text.Contains("Ignition points: 5")) throw new InvalidDataException("Unexpected burn dialog");
        }
        else
        {
            Method("Confirm").Invoke(orders, new object[] { trees, plan });
            submitted = true;
        }
        Debug.Log($"GROVE tick={tick} sites={string.Join(",", plan.Sites.Select(s => s.Cell))} exposed={plan.BorderTiles} downwind={plan.DownwindTiles} overhead={plan.OverheadTiles}");
    }

    private static MethodInfo Method(string name) =>
        typeof(PlannedBurnService).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(name);
}
