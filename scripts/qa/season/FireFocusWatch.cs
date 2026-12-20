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
    public bool WarningVisible()
    {
        var alert = (Label)typeof(TimberbornPlayerFireAlertCameraFocus)
            .GetField("_alert", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(alerts);
        return alert?.panel != null && alert.resolvedStyle.display == DisplayStyle.Flex &&
            alert.worldBound.width > 0 && alert.pickingMode == PickingMode.Position;
    }

    public void CheckWarning()
    {
        var alert = (Label)typeof(TimberbornPlayerFireAlertCameraFocus)
            .GetField("_alert", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(alerts);
        if (levels.MaxVisibleLevel != 15)
            throw new InvalidDataException("The level changed before selecting the warning");
        using var click = ClickEvent.GetPooled();
        typeof(ClickEvent).GetProperty("button").SetValue(click, 0);
        click.target = alert;
        alert.SendEvent(click);
        Record("warning");
        HideOak();
    }

    public void HideOak()
    {
        levels.SetMaxVisibleLevel(15);
        if (levels.MaxVisibleLevel != 15) throw new InvalidDataException("Could not hide the oak");
        camera.MoveTargetTo(new Vector3(67, 15, 67));
    }

    public void Record(string action) =>
        Debug.Log($"SHIFT_CUTAWAY action={action} top={levels.MaxVisibleLevel} target={camera.Target}");
}
