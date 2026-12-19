using System.IO;
using Timberborn.CameraSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.EntitySystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

public sealed partial class BellObserver
{
    private bool delivery;
    private bool saveDelivery;
    private BorrowedDutyPhase? lastDelivery;

    private void InspectCallingBell()
    {
        var tree = Section().panel.visualTree;
        var button = tree.Q<Button>("WildfireShowVolunteer");
        var status = tree.Q<Label>("WildfireFireBellStatus");
        if (selection.SelectedObject?.GetComponent<FireBellStation>() != bell ||
            button?.panel == null || button.worldBound.width <= 0 || button.resolvedStyle.display != DisplayStyle.Flex ||
            !status.text.Contains(loc.T("Wildfire.FireBell.Fetching")))
            throw new InvalidDataException("Bell did not show the volunteer fetching from shore");
        ScreenCapture.CaptureScreenshot(FileAt("delivery-bell.png"));
    }

    // Follow the selected volunteer from the bell or the restored delivery.
    // Pause only for a native save, leaving the worker's assignment intact.
    private bool InspectDelivery()
    {
        if (flagCheck is not (FlagCheck.Done or FlagCheck.Disabled)) return false;
        if (flagCheck == FlagCheck.Done && ++stable < 4) return false;
        var model = actor.GetComponent<CharacterModel>();
        camera.RestoreState(new CameraState(model.Position + Vector3.up * .36f, -6.8f, 0, 26));
        if (held < 5 || actor.Phase == lastDelivery) return false;
        var message = actor.Phase switch
        {
            BorrowedDutyPhase.FetchingWater => "Wildfire.Brigade.Fetch",
            BorrowedDutyPhase.ApproachingFire => "Wildfire.Brigade.Deliver",
            BorrowedDutyPhase.Returning => "Wildfire.Brigade.Return",
            BorrowedDutyPhase.Idle when lastDelivery == BorrowedDutyPhase.Returning => "",
            _ => null
        };
        if (message == null) return false;
        var label = DutyLabel(out var visible);
        var loaded = actor.GetComponent<WardenEquipment>().Loaded;
        bool active = actor.Phase != BorrowedDutyPhase.Idle;
        if (loaded != (actor.Phase == BorrowedDutyPhase.ApproachingFire) || visible != active ||
            label != (active ? loc.T(message) : ""))
            throw new InvalidDataException($"Unexpected volunteer label {actor.Phase} loaded={loaded} label={label}");
        var tree = Section().panel.visualTree;
        var cargo = tree.Q<Label>("GoodCarrierFragment");
        if (cargo == null || (cargo.resolvedStyle.visibility == Visibility.Hidden) != active)
            throw new InvalidDataException($"Ordinary freight row disagrees with {actor.Phase}");
        var pin = tree.Q(loaded ? "WildfireBucketFull" : "WildfireBucketEmpty");
        if ((active && (pin == null || pin.worldBound.width <= 0 || pin.pickingMode != PickingMode.Ignore)) ||
            (!active && pin != null) || tree.Q(loaded ? "WildfireBucketEmpty" : "WildfireBucketFull") != null)
            throw new InvalidDataException($"Bucket pin disagrees with {actor.Phase}");
        if (loaded && saveDelivery)
        {
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return true;
            ticker.FinishFullTick();
            if (actor.Phase != BorrowedDutyPhase.ApproachingFire || !actor.GetComponent<WardenEquipment>().Loaded)
                throw new InvalidDataException("Missed the loaded approach");
            Export("delivery.timber");
            Debug.Log($"BELL saved delivery at {field.Revision - revision}");
            saveDelivery = false;
            speed.ChangeSpeed(2);
        }
        InspectGear();
        lastDelivery = actor.Phase;
        Debug.Log($"BELL delivery actor={actor.GetComponent<EntityComponent>().EntityId} phase={actor.Phase} label={label}");
        ScreenCapture.CaptureScreenshot(FileAt($"delivery-{actor.Phase}.png"));
        return false;
    }
}
