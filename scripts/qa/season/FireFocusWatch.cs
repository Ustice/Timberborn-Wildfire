using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.LevelVisibilitySystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Alerts;

namespace Wildfire.Research;

// The oak is on level 16. A correct camera target can still leave its
// flames invisible if the player had lowered the level limit.
public sealed class FireFocusWatch(CameraService camera, ILevelVisibilityService levels,
    TimberbornPlayerFireAlertCameraFocus alerts)
{
    public void CheckWarning()
    {
        HideOak();
        var alert = (Label)typeof(TimberbornPlayerFireAlertCameraFocus)
            .GetField("_alert", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(alerts);
        if (alert?.panel == null || alert.pickingMode != PickingMode.Position)
            throw new InvalidDataException("Missing clickable warning");
        using var click = ClickEvent.GetPooled();
        typeof(ClickEvent).GetProperty("button").SetValue(click, 0);
        click.target = alert;
        alert.SendEvent(click);
        Record("warning");
        HideOak();
    }

    private void HideOak()
    {
        levels.SetMaxVisibleLevel(15);
        if (levels.MaxVisibleLevel != 15) throw new InvalidDataException("Could not hide the oak");
        camera.MoveTargetTo(new Vector3(67, 15, 67));
    }

    public void Record(string action) =>
        Debug.Log($"SHIFT_CUTAWAY action={action} top={levels.MaxVisibleLevel} target={camera.Target}");
}
