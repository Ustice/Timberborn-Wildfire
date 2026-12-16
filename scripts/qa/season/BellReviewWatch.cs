using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.CoreUI;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Withdraw consent during a review while the clock is stopped. A stale
// confirmation must not commit an order even before the next roster refresh.
public sealed class BellReviewWatch(EntityRegistry entities, EntitySelectionService selection, SpeedManager speed,
    FireSafetyField field, GroveBurn burn, PlayerClock dispatches)
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "bell-review"));
    private int frame;
    private long opening;
    private BlockObject birch;
    private FireBrigadeWorkplace donor;
    private FireBellStation bell;
    private DialogBox dialog;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (frame == 0) opening = field.Revision;
        if (++frame > 600 || frame <= 90 && (speed.CurrentSpeed != 0 || field.Revision != opening))
            throw new InvalidDataException("Missed the paused bell review");
        switch (frame)
        {
            case 1:
                bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b && b.Operational);
                donor = entities.Entities.Single(e => e.GetComponent<TemplateSpec>()?.TemplateName == "Forester.Folktails")
                    .GetComponent<FireBrigadeWorkplace>();
                birch = entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b => b && b.Positioned &&
                    b.Coordinates == new Vector3Int(39, 8, 4) && b.GetComponent<TemplateSpec>().TemplateName == "Birch");
                selection.Select(bell.GetComponent<BlockObject>());
                checkpoint("opening");
                break;
            case 15: Review(); break;
            case 25: Capture("protected"); break;
            case 30: dialog.OnUICancelled(); donor.SetVolunteers(true); break;
            case 40: checkpoint("allowed"); Review(); break;
            case 50: Capture("allowed"); break;
            case 55: donor.SetVolunteers(false); dialog.OnUIConfirmed(); break;
            case 65: checkpoint("withdrawn"); Review(); break;
            case 75: dialog.OnUIConfirmed(); break;
            case 90: checkpoint("queued"); speed.ChangeSpeed(1); break;
            case > 90 when field.Revision > opening:
                checkpoint("after-fire");
                dispatches.Finish();
                quit();
                break;
        }
    }

    private void Review()
    {
        if (!bell.HasKeeper) throw new InvalidDataException("Missing keeper");
        dialog = burn.OpenReview(birch);
        var text = string.Join(" ", dialog.GetPanel().Query<Label>().ToList().Select(l => l.text));
        Debug.Log($"BELL_REVIEW volunteers={donor.Volunteers} review={text.Replace("\n", " | ")}");
    }

    private static void Capture(string tag) =>
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, tag + ".png"));
}
