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

namespace Wildfire.Research;

// Drive only the public UI control and native cutaway on a paused, existing fire.
public sealed class HeatViewWatch(HeatView view, CameraService camera, ILevelVisibilityService levels,
    SpeedManager speed, FireSafetyField field, SparkFinderWatch sparks)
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
                break;
            case 16: Capture("plain"); break;
            case 20: toggle.value = true; break;
            case 36: Capture("heat"); break;
            case 40: Select(FieldLayer.Fire); break;
            case 56: Capture("fire"); break;
            case 60: levels.SetMaxVisibleLevel(5); break;
            case 76: Capture("lowFire"); break;
            case 80: levels.ResetMaxVisibleLevel(); Select(FieldLayer.Smoke); break;
            case 96: Capture("smoke"); break;
            case 100: levels.SetMaxVisibleLevel(5); break;
            case 116: Capture("lowSmoke"); break;
            case 120: levels.ResetMaxVisibleLevel(); Select(FieldLayer.Contamination); break;
            case 136: Capture("taint"); break;
            case 140: Select(FieldLayer.Heat); break;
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
            case 220: toggle.value = false; break;
            case 236: Capture("off"); break;
            case 241:
                checkpoint("after-view");
                toggle.value = true;
                deadline = Time.unscaledTime + 90;
                speed.ChangeSpeed(1);
                break;
        }
    }

    private void Select(FieldLayer layer)
    {
        var legend = (VisualElement)typeof(HeatView).GetField("_legend", Private).GetValue(view);
        var button = legend.Q<Button>("WildfireLayer" + layer);
        if (button?.panel == null) throw new InvalidDataException($"Missing {layer} button");
        using var click = EventBase<NavigationSubmitEvent>.GetPooled();
        click.target = button;
        button.SendEvent(click);
    }

    private void Capture(string name)
    {
        var tiles = (VisualElement)typeof(HeatView).GetField("_tiles", Private).GetValue(view);
        var columns = (FieldColumns)tiles.GetType().GetField("_columns", Private).GetValue(tiles);
        if (name is "heat" or "turned")
        {
            // Probe the same ground point before and after rotating the camera.
            Vector2 point = Camera.main.WorldToViewportPoint(new Vector3(41.5f, 6.05f, 20.5f));
            typeof(HeatView).GetMethod("ReadPointer", Private).Invoke(view, new object[] { point });
            var reading = (FieldColumns.Reading)typeof(HeatView).GetField("_hover", Private).GetValue(view);
            Debug.Log($"HEATPICK {name} x={reading.X} y={reading.Y} z={reading.Z} heat={reading.Value}");
        }
        if (name == "smoke")
        {
            Vector2 point = Camera.main.WorldToViewportPoint(new Vector3(38.5f, 6.05f, 23.5f));
            typeof(HeatView).GetMethod("ReadPointer", Private).Invoke(view, new object[] { point });
            var reading = (FieldColumns.Reading)typeof(HeatView).GetField("_hover", Private).GetValue(view);
            Debug.Log($"AIRPICK x={reading.X} y={reading.Y} z={reading.Z} smoke={reading.Smoke} taint={reading.Contamination}");
        }
        Debug.Log($"HEATVIEW {name} active={toggle.value} top={levels.MaxVisibleLevel} columns={columns.Readings.Count} peak={columns.Peak} display={tiles.resolvedStyle.display} size={tiles.worldBound.size} button={toggle.worldBound}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, name + ".png"));
    }
}
