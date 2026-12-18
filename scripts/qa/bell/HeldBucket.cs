using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

public sealed partial class BellObserver
{
    private enum Recovery { None, Remove, Reload, Replaced }
    private Recovery recovery;
    private bool sawReturn, sawDeposit;
    private int heldFrames;

    // A runner has already paid for a bucket. Remove its only return store
    // before arrival, then follow the same beaver in a second process.
    private void BeginHeldBucket(bool remove)
    {
        actor = entities.Entities.Select(e => e.GetComponent<BorrowedDutyExecutor>())
            .Single(a => a && a.GetComponent<WardenEquipment>().Loaded);
        if (actor.Phase != (remove ? BorrowedDutyPhase.Returning : BorrowedDutyPhase.Idle) ||
            actor.NativeExecutionOwned != remove || RecoveredWater() != 0)
            throw new InvalidDataException("Unexpected loaded volunteer");
        recovery = remove ? Recovery.Remove : Recovery.Reload;
        revision = field.Revision;
        start = Time.realtimeSinceStartup;
        if (remove) service.Delete(bell.GetComponent<BlockObject>());
        selection.Select(actor.GetComponent<EntityComponent>());
        speed.ChangeSpeed(2);
    }

    private void ObserveHeldBucket()
    {
        if (Time.realtimeSinceStartup - start > 30) throw new TimeoutException("Held bucket trial timed out");
        if (recovery == Recovery.Replaced)
        {
            ObserveReplacement();
            return;
        }
        if (!actor.GetComponent<WardenEquipment>().Loaded || RecoveredWater() != 0)
            throw new InvalidDataException("Water lost or recovered while still on the runner");
        if (field.Revision - revision < 6) return;
        speed.ChangeSpeed(0);
        if (speed.CurrentSpeed != 0) return;
        if (++heldFrames == 1)
        {
            ticker.FinishFullTick();
            var feet = actor.GetComponent<CharacterModel>().Position;
            camera.RestoreState(new CameraState(feet + Vector3.up * .36f, -6.8f, 0, 26));
        }
        // A foreground pine can hide the returning beaver while the pin
        // still draws correctly. Keep both views of the same paused frame.
        if (heldFrames == 12) ScreenCapture.CaptureScreenshot(FileAt("held.png"));
        if (heldFrames == 16)
        {
            var feet = actor.GetComponent<CharacterModel>().Position;
            camera.RestoreState(new CameraState(feet + Vector3.up * .36f, -6.8f, 95, 43));
        }
        if (heldFrames == 28) ScreenCapture.CaptureScreenshot(FileAt("held-side.png"));
        if (heldFrames < 32) return;
        if (actor.Phase != BorrowedDutyPhase.Idle || actor.NativeExecutionOwned ||
            entities.Entities.Any(e => e.GetComponent<FireBellStation>()))
            throw new InvalidDataException("Volunteer still returning to the deleted bell");
        var label = DutyLabel(out var visible);
        if (!visible) throw new InvalidDataException("Missing volunteer status after demolition");
        InspectHeldPin("waiting");
        var id = actor.GetComponent<EntityComponent>().EntityId;
        if (recovery == Recovery.Remove)
        {
            FinishBucket($"held={id} label={label}");
            return;
        }
        Export("held.timber");
        Debug.Log($"BELL held={id} label={label}");
        PlaceReplacement();
        recovery = Recovery.Replaced;
        speed.ChangeSpeed(2);
    }

    // A restored route can end before the worker is ready to take another
    // job. Check each stable phase on the selected actor, including that gap.
    private void InspectResumedBucket()
    {
        var label = DutyLabel(out var visible);
        bool loaded = actor.GetComponent<WardenEquipment>().Loaded;
        var phase = (actor.Phase, actor.NativeExecutionOwned, loaded) switch
        {
            (BorrowedDutyPhase.Idle, false, true) when visible && label == loc.T("Wildfire.Brigade.Holding") => "holding",
            (BorrowedDutyPhase.Returning, true, true) when visible && label == loc.T("Wildfire.Brigade.ReturnWater") => "return",
            (BorrowedDutyPhase.Idle, false, false) when !visible && string.IsNullOrEmpty(label) && sawReturn => "deposited",
            _ => throw new InvalidDataException($"Unexpected resumed bucket state {actor.Phase}, loaded={loaded}, label={label}")
        };
        if (sawDeposit && loaded) throw new InvalidDataException("Bucket refilled after return");
        sawReturn |= phase == "return";
        sawDeposit |= phase == "deposited";
        InspectHeldPin(phase, loaded);
        string shot = FileAt($"recovery-{phase}.png");
        if (!File.Exists(shot)) ScreenCapture.CaptureScreenshot(shot);
        Debug.Log($"BELL recovery actor={actor.GetComponent<EntityComponent>().EntityId} phase={phase} label={label}");
    }

    private void InspectHeldPin(string phase, bool? expectWater = null)
    {
        var tree = Section().panel.visualTree;
        var model = actor.GetComponent<CharacterModel>();
        var full = tree.Query<VisualElement>("WildfireBucketFull").ToList();
        var empty = tree.Query<VisualElement>("WildfireBucketEmpty").ToList();
        int visible = full.Count(pin => pin.resolvedStyle.display == DisplayStyle.Flex &&
            pin.worldBound.width > 0 && pin.pickingMode == PickingMode.Ignore);
        Debug.Log($"BELL pin={phase} model={model.Model.gameObject.activeInHierarchy} full={full.Count} empty={empty.Count} visible={visible}");
        if (expectWater is { } water && (empty.Count != 0 || full.Count != (water ? 1 : 0) || visible != full.Count))
            throw new InvalidDataException("Bucket pin differs from the selected volunteer's inventory");
    }

    private VisualElement Section() => (VisualElement)typeof(BrigadeDutyFragment)
        .GetField("_root", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);

    private string DutyLabel(out bool visible)
    {
        var section = Section();
        var label = section.Q<Label>("WildfireBrigadeDuty");
        if (selection.SelectedObject?.GetComponent<BorrowedDutyExecutor>() != actor || section.panel == null)
            throw new InvalidDataException("Lost volunteer selection");
        visible = section.resolvedStyle.display != DisplayStyle.None && label.worldBound.width > 0;
        return label.text;
    }

    // Face the path across from the old site, leaving the rubble in place.
    private void PlaceReplacement()
    {
        var blueprint = templates.GetTemplate("Wildfire.FireBell.Folktails").Blueprint;
        var spec = blueprint.Specs.OfType<BlockObjectSpec>().Single();
        var site = new Placement(new Vector3Int(17, 23, 4), Orientation.Cw180, default);
        var door = PositionedEntrance.From(spec.GetBlocks(), spec.Entrance, site).Coordinates;
        if (!validator.BlocksValid(spec, site) || door != new Vector3Int(17, 21, 4))
            throw new InvalidDataException($"Invalid replacement bell site, door={door}");
        var building = construction.CreateAsFinished(new EntitySetup.Builder(blueprint), site);
        bell = building.GetComponent<FireBellStation>();
        if (bell.Returns.AmountInStock("Water") != 0) throw new InvalidDataException("New bell already stocked");
        Debug.Log($"BELL replacement={bell.GetComponent<EntityComponent>().EntityId} water=0");
    }

    private void ObserveReplacement()
    {
        var label = DutyLabel(out var visible);
        var loaded = actor.GetComponent<WardenEquipment>().Loaded;
        var amount = bell.Returns.AmountInStock("Water");
        if (amount + (loaded ? 1 : 0) != 1 || RecoveredWater() != 0)
            throw new InvalidDataException("Water balance changed during recovery");
        if (loaded)
        {
            if (!sawReturn && actor.Phase == BorrowedDutyPhase.Returning && actor.NativeExecutionOwned &&
                visible && label == loc.T("Wildfire.Brigade.ReturnWater"))
            {
                sawReturn = true;
                Debug.Log($"BELL returning={actor.GetComponent<EntityComponent>().EntityId} label={label}");
            }
            return;
        }
        speed.ChangeSpeed(0);
        if (speed.CurrentSpeed != 0) return;
        var worker = actor.GetComponent<Worker>();
        var keeper = worker.Employed && worker.Workplace == bell.Workplace;
        var correctRole = keeper
            ? visible && label == loc.T("Wildfire.Brigade.Keeper")
            : !visible && string.IsNullOrEmpty(label);
        if (!correctRole) return;
        InspectHeldPin("deposited");
        Debug.Log($"BELL deposited keeper={keeper} visible={visible} label={label}");
        ticker.FinishFullTick();
        if (!sawReturn || actor.NativeExecutionOwned || actor.Phase != BorrowedDutyPhase.Idle ||
            bell.Returns.AmountInStock("Water") != 1 || RecoveredWater() != 0)
            throw new InvalidDataException("Expected one completed trip to the replacement bell");
        FinishBucket($"restored={actor.GetComponent<EntityComponent>().EntityId} water=1");
    }

    private void FinishBucket(string receipt)
    {
        Export("after.timber");
        Debug.Log("BELL finished " + receipt);
        finished = true;
        Application.Quit();
    }
}
