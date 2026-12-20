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
    private bool captured;
    private static readonly Vector3 Oak = new(65.5f, 16, 56.5f);

    public bool WarningVisible(Button showFire)
    {
        alert = showFire.panel.visualTree.Q<Label>("Alert");
        return alert?.resolvedStyle.display == DisplayStyle.Flex && alert.worldBound.width > 0 &&
            alert.panel.Pick(alert.worldBound.center) == alert;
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

    public void Record(string action)
    {
        Debug.Log($"SHIFT_CUTAWAY action={action} top={levels.MaxVisibleLevel} target={camera.Target}");
        if (levels.MaxVisibleLevel != 16 || camera.Target != Oak)
            throw new InvalidDataException($"Hidden oak after {action}");
    }

    public bool Centered(long age)
    {
        if (captured || age < 3) return false;
        var screen = Camera.main.WorldToViewportPoint(Oak);
        if (screen.z > 0 && Mathf.Abs(screen.x - .5f) < .05f && Mathf.Abs(screen.y - .5f) < .05f &&
            levels.MaxVisibleLevel == 16)
        {
            captured = true;
            Debug.Log($"SHIFT_REVEALED age={age} screen={screen}");
            return true;
        }
        if (age >= 10) throw new InvalidDataException($"Oak still off screen at {screen}");
        return false;
    }
}
