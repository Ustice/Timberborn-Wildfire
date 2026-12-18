using System;
using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Rendering;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse.Presentation;

namespace Wildfire.Research;

// Reopen an actual three-worker response. The reserve trial toggles backup on and off while paused.
public sealed class BrigadePanelWatch(EntityRegistry entities, EntitySelectionService selection, CameraService camera)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    public bool Active { get; } = File.Exists(FileAt("brigade-panel"));
    private readonly string mode = File.Exists(FileAt("brigade-panel")) ? File.ReadAllText(FileAt("brigade-panel")) : "";
    private bool InspectPins => mode is "markers" or "reserve";
    private bool Find => mode == "find" || InspectPins;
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
        camera.RestoreState(new CameraState(selected ? selected.GetComponent<CharacterModel>().Position : entity.GameObject.transform.position, -3f, 3, 38));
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

    private static void Markers(string tag, FireBellPreparationFragment fragment)
    {
        var root = Section(fragment).panel.visualTree;
        var centers = new System.Collections.Generic.List<Vector2>(3);
        int empty = 0, full = 0;
        foreach (var name in new[] { "WildfireBucketEmpty", "WildfireBucketFull" })
        {
            foreach (var pin in root.Query<VisualElement>(name).ToList())
            {
                if (pin.pickingMode != PickingMode.Ignore) throw new InvalidDataException("Bucket blocks selection");
                if (name == "WildfireBucketFull") full++;
                else empty++;
                if (pin.resolvedStyle.display != DisplayStyle.Flex || pin.worldBound.width <= 0) continue;
                foreach (var previous in centers)
                    if (Vector2.Distance(previous, pin.worldBound.center) < 34)
                        throw new InvalidDataException("Overlapping volunteer icons");
                centers.Add(pin.worldBound.center);
            }
        }
        Debug.Log($"BRIGADE_PINS {tag} empty={empty} full={full} visible={centers.Count}");
    }

    // A panel-time comparison can pass with both the model and its pin one
    // frame behind. Measure against the camera that renders the screenshot.
    private static void CheckRenderedPin(string tag, VisualElement pin, BorrowedDutyExecutor volunteer)
    {
        int frame = Time.frameCount;
        RenderPipelineManager.beginCameraRendering += Sample;

        void Sample(ScriptableRenderContext _, Camera scene)
        {
            if (scene != Camera.main) return;
            RenderPipelineManager.beginCameraRendering -= Sample;
            if (Time.frameCount != frame || !volunteer || pin.parent == null) return;
            var model = volunteer.GetComponent<CharacterModel>().Position;
            var view = scene.WorldToViewportPoint(model + Vector3.up * .72f);
            var size = pin.parent.contentRect.size;
            var target = new Vector2(view.x * size.x, (1 - view.y) * size.y);
            var tip = new Vector2(pin.worldBound.center.x, pin.worldBound.yMax);
            Debug.Log(FormattableString.Invariant($"PIN_TARGET {tag} distance={Vector2.Distance(tip, target):F3} root_offset={Vector3.Distance(model, volunteer.GameObject.transform.position):F3}"));
        }
    }

    private void Check(string tag, FireBellPreparationFragment fragment)
    {
        var root = Section(fragment).panel.visualTree;
        Markers(tag, fragment);
        var pin = root.Q("WildfireBucketEmpty") ?? root.Q("WildfireBucketFull");
        if (pin != null) CheckRenderedPin(tag, pin, selected);
        var cargo = root.Q<Label>("GoodCarrierFragment");
        var label = root.Q<Label>("WildfireBrigadeDuty");
        string duty = label == null || label.parent.resolvedStyle.display == DisplayStyle.None ? "hidden" : label.text;
        string freight = cargo.resolvedStyle.visibility == Visibility.Hidden &&
            cargo.resolvedStyle.position == Position.Absolute ? "hidden" : cargo.text;
        Debug.Log($"BRIGADE {tag} phase={selected.Phase} cargo={freight} duty={duty}");
        FrameWatch.Screenshot(FileAt($"duty-{tag}.png"));
    }

    public bool WatchDelivery { get; private set; } = File.Exists(FileAt("delivery-panel"));

    // A distant volunteer can leave first and arrive after the fire goes
    // out. Observe a runner near the basin without changing any assignment.
    public void FollowDelivery(FireBellPreparationFragment panel, SpeedManager speed, long revision)
    {
        if (revision > 60) throw new TimeoutException("No complete warehouse delivery");
        if (!selected)
        {
            var floor = WarehouseBell.BasinFloor;
            var bank = new Vector3(floor.x + .5f, floor.z + 1, floor.y + .5f);
            foreach (var entity in entities.Entities)
            {
                if (entity.GetComponent<BorrowedDutyExecutor>()?.Phase != BorrowedDutyPhase.FetchingWater) continue;
                if (Vector3.Distance(entity.Transform.position, bank) > 10f) continue;
                Select(entity.EntityId.ToString());
                speed.ChangeSpeed(1);
                break;
            }
            return;
        }

        // Recenter at the transition, then wait for the camera, LateUpdate
        // and the panel before reading the actual on-screen position.
        var phase = selected.Phase;
        if (phase != last)
        {
            last = phase;
            settled = 0;
            camera.RestoreState(new CameraState(selected.GetComponent<CharacterModel>().Position, -3f, 3, 38));
        }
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
            case 48 when InspectPins:
                camera.RestoreState(new CameraState(new Vector3(35, 4, 26), -2.8f, 8, 50));
                break;
            case 54 when mode == "reserve":
                var supply = Section(panel).Q<Toggle>("Wildfire.FireBell.AllowTank");
                if (supply.value) throw new InvalidDataException("Expected shore-only bell on reload");
                supply.value = true;
                break;
            case 63 when Find:
                if (mode == "reserve")
                {
                    var help = Section(panel).Q<Label>("WildfireTankHelp");
                    if (help.resolvedStyle.display != DisplayStyle.Flex || help.worldBound.width <= 0)
                        throw new InvalidDataException("Missing backup supply label");
                    Debug.Log($"BRIGADE reserve={help.text}");
                }
                Markers("bell", panel);
                FrameWatch.Screenshot(FileAt("duty-bell.png"));
                break;
            case 65 when mode == "reserve":
                Section(panel).Q<Toggle>("Wildfire.FireBell.AllowTank").value = false;
                break;
            case 67 when Find: FindVolunteer(panel); break;
            case 89:
                if (Find)
                {
                    selected = selection.SelectedObject?.GetComponent<BorrowedDutyExecutor>();
                    if (!selected || selected.EntityId != Guid.Parse(Delivery) ||
                        Vector3.Distance(camera.Target, InspectPins
                            ? selected.GetComponent<CharacterModel>().Position : selected.GameObject.transform.position) > .1f)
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
