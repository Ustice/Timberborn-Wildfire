using System.IO;
using Timberborn.EntitySystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Research;

public sealed partial class BellObserver
{
    private readonly bool reviewIncoming = File.Exists(FileAt("incoming"));
    private int reviewFrame;
    private bool followed, cleared;

    // The worker panel has already verified a loaded walk. Pause on that
    // same trip and follow it back from the receiving bell's own controls.
    private bool InspectReceivingBell()
    {
        if (!sawReturn || cleared || (followed && !sawDeposit)) return false;
        speed.ChangeSpeed(0);
        if (speed.CurrentSpeed != 0) return true;
        if (++reviewFrame == 1) selection.Select(bell);
        if (reviewFrame < 8) return true;
        var tree = Section().panel.visualTree;
        var button = tree.Q<Button>("WildfireShowVolunteer");
        if (reviewFrame == 8)
        {
            var status = tree.Q<Label>("WildfireFireBellStatus");
            string expected = followed ? loc.T("Wildfire.FireBell.Returns", 1, 3)
                : loc.T("Wildfire.FireBell.Incoming", 0, 3, 1);
            string phase = followed ? "stored" : "incoming";
            ScreenCapture.CaptureScreenshot(FileAt($"bell-{phase}.png"));
            if (selection.SelectedObject?.GetComponent<FireBellStation>() != bell ||
                status?.panel == null || !status.text.Contains(expected) || button?.panel == null ||
                button.resolvedStyle.display != (followed ? DisplayStyle.None : DisplayStyle.Flex) ||
                (!followed && button.worldBound.width <= 0))
                throw new InvalidDataException($"Receiving bell {phase} shows {status?.text}, expected {expected}");
            InspectHeldPin(phase, !followed);
        }
        if (reviewFrame < 12) return true;
        if (reviewFrame == 12)
        {
            if (followed) selection.Select(actor.GetComponent<EntityComponent>());
            else
            {
                using var click = EventBase<NavigationSubmitEvent>.GetPooled();
                click.target = button;
                button.SendEvent(click);
            }
            return true;
        }
        if (reviewFrame < 18) return true;
        if (selection.SelectedObject?.GetComponent<BorrowedDutyExecutor>() != actor)
            throw new InvalidDataException("Receiving bell lost the returning volunteer");
        Debug.Log($"BELL receiving stored={followed} actor={actor.GetComponent<EntityComponent>().EntityId}");
        cleared = followed;
        followed = true;
        reviewFrame = 0;
        speed.ChangeSpeed(2);
        return true;
    }
}
