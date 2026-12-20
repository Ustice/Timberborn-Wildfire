using System.IO;
using Timberborn.CameraSystem;
using Timberborn.LevelVisibilitySystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Research;

// The oak is on level 16. A correct camera target can still leave its
// flames invisible if the player had lowered the level limit.
public sealed class FireFocusWatch(CameraService camera, ILevelVisibilityService levels)
{
    private Label alert;

    public bool WarningVisible(Button showFire)
    {
        alert = showFire.panel.visualTree.Q<Label>("Alert");
        return alert?.resolvedStyle.display == DisplayStyle.Flex && alert.worldBound.width > 0;
    }

    public void CheckWarning()
    {
        Debug.Log($"SHIFT_NOTICE picking={alert.pickingMode} text={alert.text}");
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
