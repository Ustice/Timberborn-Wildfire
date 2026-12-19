using System.IO;
using Timberborn.EntitySystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

public sealed partial class BellObserver
{
    private enum FlagCheck { Disabled, Before, Fetch, SelectBell, CheckBell, Click, Follow, Return, After, Done }
    private FlagCheck flagCheck;
    private int stable;

    private void InspectWorkplace()
    {
        if (flagCheck is FlagCheck.Disabled or FlagCheck.Done) return;
        if (++stable < 5) return;
        switch (flagCheck)
        {
            case FlagCheck.Before:
                CheckFlag("before", false);
                speed.ChangeSpeed(2);
                break;
            case FlagCheck.Fetch:
                // The actor can accept a call after the panel update. Wait
                // through layout just as for the empty return below.
                if (actor.Phase != BorrowedDutyPhase.FetchingWater || !actor.NativeExecutionOwned || held < 3) return;
                CheckFlag("away", true);
                if (!delivery) { flagCheck = FlagCheck.Click; stable = 0; return; }
                break;
            case FlagCheck.SelectBell:
                selection.Select(bell);
                break;
            case FlagCheck.CheckBell:
                InspectCallingBell();
                break;
            case FlagCheck.Click:
                var button = Section().panel.visualTree.Q<Button>("WildfireShowVolunteer");
                using (var click = EventBase<NavigationSubmitEvent>.GetPooled())
                {
                    click.target = button;
                    button.SendEvent(click);
                }
                if (delivery) { flagCheck = FlagCheck.Done; stable = 0; return; }
                break;
            case FlagCheck.Follow:
                if (actor.Phase != BorrowedDutyPhase.ApproachingFire || held < 3) return;
                var label = DutyLabel(out bool visible);
                if (!visible || label != loc.T("Wildfire.Brigade.Deliver") || !actor.GetComponent<WardenEquipment>().Loaded)
                    throw new InvalidDataException("Workplace did not lead to the worker delivering water");
                Debug.Log("BELL followed workplace volunteer");
                selection.Select(donor.GetComponent<EntityComponent>());
                break;
            case FlagCheck.Return:
                if (actor.Phase != BorrowedDutyPhase.Returning || held < 3) return;
                CheckFlag("return", true);
                break;
            case FlagCheck.After:
                if (actor.Phase != BorrowedDutyPhase.Idle || actor.NativeExecutionOwned || held < 3) return;
                CheckFlag("after", false);
                break;
        }
        ++flagCheck;
        stable = 0;
    }

    private void CheckFlag(string stage, bool away)
    {
        var root = Section().panel.visualTree.Q("WildfireFireBellPreparation");
        var button = root.Q<Button>("WildfireShowVolunteer");
        var label = root.Q<Label>("WildfireFireBellStatus");
        var expected = away ? loc.T("Wildfire.FireBell.OnDuty", 1, 1) : string.Empty;
        if (selection.SelectedObject?.GetComponent<FireBrigadeWorkplace>() != donor ||
            root.resolvedStyle.display != DisplayStyle.Flex || label.text != expected ||
            label.resolvedStyle.display != (away ? DisplayStyle.Flex : DisplayStyle.None) ||
            (away && label.worldBound.width <= 0) ||
            button.resolvedStyle.display != (away ? DisplayStyle.Flex : DisplayStyle.None) ||
            (away && (button.worldBound.width <= 0 || button.text != loc.T("Wildfire.FireBell.ShowVolunteer"))))
            throw new InvalidDataException($"Unexpected flag panel {stage} root={root.resolvedStyle.display} " +
                $"label={label.text} expected={expected} width={label.worldBound.width} " +
                $"button={button.resolvedStyle.display} text={button.text} width={button.worldBound.width}");
        Debug.Log($"BELL workplace {stage} label={label.text}");
        ScreenCapture.CaptureScreenshot(FileAt($"flag-{stage}.png"));
    }
}
