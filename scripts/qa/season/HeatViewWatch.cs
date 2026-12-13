using System;
using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.LevelVisibilitySystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Drive only the public UI control and native cutaway on a paused, existing fire.
public sealed class HeatViewWatch(HeatView view, CameraService camera, ILevelVisibilityService levels)
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "heat-view"));
    private int frame;
    private Toggle toggle;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public void Observe(Action<string> checkpoint, Action quit)
    {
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
            case 40: levels.SetMaxVisibleLevel(3); break;
            case 56: Capture("floor"); break;
            case 60:
                levels.ResetMaxVisibleLevel();
                camera.RestoreState(new CameraState(new Vector3(39, 6, 22), .25f, 83, 51));
                break;
            case 76: Capture("turned"); break;
            case 80: toggle.value = false; break;
            case 96: Capture("off"); break;
            case 101: checkpoint("after-view"); quit(); break;
        }
    }

    private void Capture(string name)
    {
        var tiles = (VisualElement)typeof(HeatView).GetField("_tiles", Private).GetValue(view);
        var columns = (HeatColumns)tiles.GetType().GetField("_columns", Private).GetValue(tiles);
        Debug.Log($"HEATVIEW {name} active={toggle.value} top={levels.MaxVisibleLevel} columns={columns.Readings.Count} peak={columns.Peak} display={tiles.resolvedStyle.display} size={tiles.worldBound.size} button={toggle.worldBound}");
        ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, name + ".png"));
    }
}
