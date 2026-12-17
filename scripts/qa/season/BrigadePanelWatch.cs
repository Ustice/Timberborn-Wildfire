using System;
using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse.Presentation;

namespace Wildfire.Research;

// Reopen an actual three-worker response. Only selection, camera and speed change.
public sealed class BrigadePanelWatch(EntityRegistry entities, EntitySelectionService selection, CameraService camera)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    public bool Active { get; } = File.Exists(FileAt("brigade-panel"));
    private bool Find => File.ReadAllText(FileAt("brigade-panel")) == "find";
    private const string Delivery = "447cfe69-2f49-4b6e-b971-7ca167fc32b2";
    private int frame;
    private BorrowedDutyExecutor selected;
    private float deadline;
    private bool returning;
    private BorrowedDutyPhase last;
    private int settled;

    private void Select(string id)
    {
        var entity = entities.GetEntity(Guid.Parse(id));
        selected = entity.GetComponent<BorrowedDutyExecutor>();
        selection.Select(entity);
        camera.RestoreState(new CameraState(entity.GameObject.transform.position, -3f, 3, 38));
    }

    private static VisualElement Section(FireBellPreparationFragment fragment) =>
        (VisualElement)typeof(FireBellPreparationFragment)
            .GetField("_root", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fragment);

    private void FindVolunteer(FireBellPreparationFragment fragment)
    {
        var button = Section(fragment).Q<Button>("WildfireShowVolunteer");
        if (button?.panel == null || button.worldBound.width <= 0 || button.resolvedStyle.display != DisplayStyle.Flex ||
            button.text != "Show volunteer") throw new InvalidDataException("Missing brigade locator");
        using var click = EventBase<NavigationSubmitEvent>.GetPooled();
        click.target = button;
        button.SendEvent(click);
    }

    private void Check(string tag, FireBellPreparationFragment fragment)
    {
        var root = Section(fragment).panel.visualTree;
        var cargo = root.Q<Label>("GoodCarrierFragment");
        var label = root.Q<Label>("WildfireBrigadeDuty");
        string duty = label == null || label.parent.resolvedStyle.display == DisplayStyle.None ? "hidden" : label.text;
        string freight = cargo.resolvedStyle.visibility == Visibility.Hidden &&
            cargo.resolvedStyle.position == Position.Absolute ? "hidden" : cargo.text;
        Debug.Log($"BRIGADE {tag} phase={selected.Phase} cargo={freight} duty={duty}");
        FrameWatch.Screenshot(FileAt($"duty-{tag}.png"));
    }

    public bool WatchDelivery { get; private set; } = File.Exists(FileAt("delivery-panel"));

    // Follow the first real shore trip without changing the worker's assignment.
    public void FollowDelivery(FireBellPreparationFragment panel, SpeedManager speed, long revision)
    {
        if (revision > 60) throw new TimeoutException("No complete warehouse delivery");
        if (!selected)
        {
            foreach (var entity in entities.Entities)
            {
                if (entity.GetComponent<BorrowedDutyExecutor>()?.Phase != BorrowedDutyPhase.FetchingWater) continue;
                Select(entity.EntityId.ToString());
                speed.ChangeSpeed(1);
                break;
            }
            return;
        }

        // Wait for LateUpdate and the panel refresh after a state transition.
        var phase = selected.Phase;
        if (phase != last) { last = phase; settled = 0; }
        if (++settled != 3) return;
        string tag = phase switch
        {
            BorrowedDutyPhase.FetchingWater => "fetch",
            BorrowedDutyPhase.ApproachingFire => "loaded",
            BorrowedDutyPhase.Returning => "empty",
            BorrowedDutyPhase.Idle => "idle",
            _ => null
        };
        if (tag == null) return;
        if (selection.SelectedObject?.GetComponent<BorrowedDutyExecutor>() != selected)
            throw new InvalidDataException("Lost the selected volunteer");
        var bucket = selected.GetComponent<BrigadeBucketPresentation>();
        var view = typeof(BrigadeBucketPresentation).GetField("_shown", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(bucket);
        Debug.Log($"DELIVERY {tag} actor={selected.EntityId:N} view={view}");
        camera.RestoreState(new CameraState(selected.GameObject.transform.position, -3f, 3, 38));
        Check(tag, panel);
        if (phase != BorrowedDutyPhase.Idle) return;
        WatchDelivery = false;
        speed.ChangeSpeed(3);
    }

    public void Observe(Action<string> save, SpeedManager speed, Action quit, long revision, FireBellPreparationFragment panel)
    {
        switch (++frame)
        {
            case 1:
                deadline = Time.unscaledTime + 120;
                save("opening");
                Select("96302ec6-7c0e-4511-9a95-a77365ade10c");
                break;
            case 17: Check("keeper", panel); break;
            case 23: Select("80f91d47-7469-491f-a133-3396f26d106f"); break;
            case 40: Check("fetch", panel); break;
            case 46: Select(Find ? "c0648602-40e4-47c3-a1e4-a1929238ce75" : Delivery); break;
            case 63 when Find: FrameWatch.Screenshot(FileAt("duty-bell.png")); break;
            case 67 when Find: FindVolunteer(panel); break;
            case 89:
                if (Find)
                {
                    selected = selection.SelectedObject?.GetComponent<BorrowedDutyExecutor>();
                    if (!selected || selected.EntityId != Guid.Parse(Delivery) ||
                        Vector3.Distance(camera.Target, selected.GameObject.transform.position) > .1f)
                        throw new InvalidDataException("Expected selection and camera on the loaded volunteer");
                    Debug.Log($"BRIGADE found={selected.EntityId}");
                }
                Check("loaded", panel);
                break;
            case 96: speed.ChangeSpeed(1); break;
        }
        if (frame <= 96) return;
        if (Time.unscaledTime > deadline || revision > 100) throw new TimeoutException("Volunteer did not complete a trip");
        var phase = selected.Phase;
        if (phase != last) { last = phase; settled = 0; }
        if (++settled != 3) return;
        if (phase == BorrowedDutyPhase.Returning && !returning)
        {
            save("return");
            returning = true;
            Check("return", panel);
            speed.ChangeSpeed(1);
        }

        if (phase != BorrowedDutyPhase.Idle || !returning) return;
        save("end");
        Check("idle", panel);
        quit();
    }
}
