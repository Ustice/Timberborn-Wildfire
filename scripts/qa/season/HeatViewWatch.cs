using System;
using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.TimeSystem;
using Timberborn.LevelVisibilitySystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Drive only the public UI control and native cutaway on a paused, existing fire.
public sealed class HeatViewWatch(HeatView view, CameraService camera, ILevelVisibilityService levels,
    SpeedManager speed, FireSafetyField field, SparkFinderWatch sparks, ITimberbornWindProvider wind)
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "heat-view"));
    private int frame;
    private Toggle toggle;
    private float deadline, settle;
    private long pausedRevision;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (sparks.Active) { sparks.Observe(checkpoint, quit); return; }
        if (frame == 0 && File.ReadAllText(Path.Combine(GroveDrill.Directory, "heat-view")) == "plume")
            plume = true;
        if (plume) { ObservePlume(checkpoint, quit); return; }
        if (frame >= 241)
        {
            if (Time.unscaledTime > deadline) throw new TimeoutException("Heat did not advance");
            if (field.Revision < 12) return;
            if (settle == 0)
            {
                // Speed changes can take a frame. Save only once the field cannot
                // advance between the checkpoint and the next UI sample.
                speed.ChangeSpeed(0);
                if (speed.CurrentSpeed != 0) return;
                checkpoint("advanced");
                pausedRevision = field.Revision;
                settle = Time.unscaledTime + .5f;
            }
            else if (Time.unscaledTime >= settle)
            {
                if (field.Revision != pausedRevision) throw new InvalidDataException("Field moved after pause");
                if (frame == 241) Capture("advanced");
                if (++frame > 246) quit();
            }
            return;
        }
        switch (++frame)
        {
            case 1:
                camera.RestoreState(new CameraState(new Vector3(38, 6, 23), 1.25f, 3, 58));
                levels.ResetMaxVisibleLevel();
                toggle = (Toggle)typeof(HeatView).GetField("_toggle", Private).GetValue(view);
                if (toggle.panel == null || toggle.value) throw new InvalidDataException("Expected mounted heat toggle off");
                // A missing key blueprint leaves a usable mouse button. Catch that packaging failure too.
                if (typeof(HeatView).GetField("_binding", Private).GetValue(view) == null)
                    throw new InvalidDataException("Heat view shortcut not bound");
                break;
            case 16: Capture("plain"); break;
            case 20: toggle.value = true; break;
            case 36: Capture("heat"); break;
            case 60: levels.SetMaxVisibleLevel(5); break;
            case 76: Capture("lowHeat"); break;
            case 80: levels.ResetMaxVisibleLevel(); Select("Air"); break;
            case 96: Capture("smoke"); break;
            case 100: levels.SetMaxVisibleLevel(5); break;
            case 116: Capture("lowSmoke"); break;
            case 120: levels.ResetMaxVisibleLevel(); break;
            case 136: Capture("restoredAir"); break;
            case 140: Select("Heat"); break;
            case 156: Capture("restored"); break;
            case 160: levels.SetMaxVisibleLevel(5); break;
            case 176: Capture("floor"); break;
            case 180: levels.SetMaxVisibleLevel(3); break;
            case 196: Capture("buried"); break;
            case 200:
                levels.ResetMaxVisibleLevel();
                camera.RestoreState(new CameraState(new Vector3(39, 6, 22), .25f, 83, 51));
                break;
            case 216: Capture("turned"); break;
            case 218: Select("Risk"); break;
            case 225:
                CheckLabels("risk");
                FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "risk.png"));
                break;
            case 227: Select("Heat"); break;
            case 229: toggle.value = false; break;
            case 236: Capture("off"); break;
            case 241:
                checkpoint("after-view");
                toggle.value = true;
                deadline = Time.unscaledTime + 90;
                speed.ChangeSpeed(1);
                break;
        }
    }

    private bool plume;
    private Toggle fade;

    private void ObservePlume(Action<string> checkpoint, Action quit)
    {
        switch (++frame)
        {
            case 1:
                camera.RestoreState(new CameraState(new Vector3(65, 16, 54), .6f, 3, 58));
                levels.ResetMaxVisibleLevel();
                toggle = (Toggle)typeof(HeatView).GetField("_toggle", Private).GetValue(view);
                break;
            case 16: toggle.value = true; break;
            case 20: Select("Air"); break;
            case 36: Capture("plume"); break;
            case 40: levels.SetMaxVisibleLevel(15); break;
            case 56: Capture("under"); break;
            case 60:
                levels.ResetMaxVisibleLevel();
                toggle.value = false;
                fade = (Toggle)typeof(HeatView).GetField("_fadeToggle", Private).GetValue(view);
                if (fade.panel == null || fade.value ||
                    typeof(HeatView).GetField("_fadeBinding", Private).GetValue(view) == null)
                    throw new InvalidDataException("Effects toggle or shortcut unavailable");
                break;
            case 90: CheckFade("full", false); break;
            case 96: fade.value = true; break;
            case 126: CheckFade("faded", true); break;
            case 132: fade.value = false; break;
            case 162: CheckFade("normal", false); break;
            case 170: checkpoint("after-view"); break;
            case 180: quit(); break;
        }
    }

    private void CheckFade(string name, bool expected)
    {
        var runtime = typeof(HeatView).GetField("_runtime", Private).GetValue(view);
        bool enabled = (bool)runtime.GetType().GetProperty("FadeFireEffects", Private).GetValue(runtime);
        if (toggle.value || fade.value != expected || enabled != expected)
            throw new InvalidDataException($"Effects fade did not toggle independently at {name}");
        Debug.Log($"SMOKEFADE {name} fade={enabled} heat={toggle.value}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, name + ".png"));
    }

    private VisualElement Legend => (VisualElement)typeof(HeatView).GetField("_legend", Private).GetValue(view);

    private void Select(string layer)
    {
        var button = Legend.Q<Button>("WildfireLayer" + layer);
        if (button?.panel == null) throw new InvalidDataException($"Missing {layer} button");
        using var click = EventBase<NavigationSubmitEvent>.GetPooled();
        click.target = button;
        button.SendEvent(click);
    }

    private void CheckLabels(string name)
    {
        if (name == "risk" && Legend.Q("WildfireRiskKey").worldBound.width <= 0)
            throw new InvalidDataException("Risk legend did not open");
        // Check the computed HUD style. The same native text class inherits
        // different foregrounds here and in the selection panel.
        foreach (var label in Legend.Query<Label>().ToList())
            if (label.worldBound.width > 0 && label.worldBound.height > 0 && label.resolvedStyle.color.grayscale < .65f)
                throw new InvalidDataException($"Dark legend label at {name}: {label.text}");
    }

    // Compare the actual rotated visual element to the projected map vector,
    // independently of the burn preview's direction names and angle calculation.
    private void CheckWind(string name)
    {
        CheckLabels(name);
        var row = Legend.Q("WildfireWind");
        var arrow = row[0];
        var sample = wind.CurrentWind;
        var cam = Camera.main;
        var point = cam.transform.position + cam.transform.forward * 50;
        Vector2 delta = cam.WorldToScreenPoint(point + new Vector3(sample.DirectionX, 0, sample.DirectionY))
            - cam.WorldToScreenPoint(point);
        Vector2 rendered = arrow.worldTransform.MultiplyVector(Vector3.right);
        float alignment = Vector2.Dot(rendered.normalized, new Vector2(delta.x, -delta.y).normalized);
        var percent = Math.Round(sample.Strength * 100);
        if (percent <= 0 || arrow.worldBound.width < 1 || alignment < .9238f ||
            !row.Q<Label>().text.Contains($"{percent}%"))
            throw new InvalidDataException($"Wind indicator disagrees with the map at {name}: {alignment}");
        Debug.Log($"HEATWIND {name} percent={percent} dx={rendered.x} dy={rendered.y} alignment={alignment}");
    }

    private FieldColumns.Reading Background()
    {
        var hover = typeof(HeatView).GetField("_hover", Private).GetValue(view);
        return (FieldColumns.Reading)hover.GetType().GetProperty("Background").GetValue(hover);
    }

    private void Capture(string name)
    {
        var tiles = (VisualElement)typeof(HeatView).GetField("_tiles", Private).GetValue(view);
        var columns = (FieldColumns)tiles.GetType().GetField("_columns", Private).GetValue(tiles);
        if (toggle.value)
        {
            CheckWind(name);
            var markers = (FieldColumns)tiles.GetType().GetField("_markers", Private).GetValue(tiles);
            Debug.Log($"HEATMARK {name} columns={markers.Readings.Count} peak={markers.Peak}");
        }
        if (name == "plume")
        {
            Vector2 point = Camera.main.WorldToViewportPoint(new Vector3(65.5f, 16.05f, 54.5f));
            typeof(HeatView).GetMethod("ReadPointer", Private).Invoke(view, new object[] { point });
            var hover = typeof(HeatView).GetField("_hover", Private).GetValue(view);
            var smoke = Background();
            var taint = (FieldColumns.Reading)hover.GetType().GetProperty("Marker").GetValue(hover);
            Debug.Log($"PLUMEPICK x={smoke.X} y={smoke.Y} smoke={smoke.Smoke},{smoke.Contamination},{smoke.Z} taint={taint.Smoke},{taint.Contamination},{taint.Z}");
        }
        if (name is "heat" or "turned")
        {
            // Probe the same ground point before and after rotating the camera.
            Vector2 point = Camera.main.WorldToViewportPoint(new Vector3(41.5f, 6.05f, 20.5f));
            typeof(HeatView).GetMethod("ReadPointer", Private).Invoke(view, new object[] { point });
            var reading = Background();
            Debug.Log($"HEATPICK {name} x={reading.X} y={reading.Y} z={reading.Z} heat={reading.Value}");
        }
        if (name == "smoke")
        {
            Vector2 point = Camera.main.WorldToViewportPoint(new Vector3(38.5f, 6.05f, 23.5f));
            typeof(HeatView).GetMethod("ReadPointer", Private).Invoke(view, new object[] { point });
            var reading = Background();
            Debug.Log($"AIRPICK x={reading.X} y={reading.Y} z={reading.Z} smoke={reading.Smoke} taint={reading.Contamination}");
        }
        Debug.Log($"HEATVIEW {name} active={toggle.value} top={levels.MaxVisibleLevel} columns={columns.Readings.Count} peak={columns.Peak} display={tiles.resolvedStyle.display} size={tiles.worldBound.size} button={toggle.worldBound}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, name + ".png"));
    }
}
