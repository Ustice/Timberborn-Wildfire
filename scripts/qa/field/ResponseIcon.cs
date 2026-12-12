using System.IO;
using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.ToolSystem;
using UnityEngine;

namespace Wildfire.Research;

internal static class ResponseIcon
{
    // Look in the usual player toolbar before unpausing. No tool is placed.
    internal static void Inspect(ToolGroupService groups, int frame)
    {
        if (frame == 20) groups.EnterToolGroup(groups.GetGroup("BlockObjectToolGroupSpec.Water"));
        if (frame == 40) ScreenCapture.CaptureScreenshot(Path.Combine(GroveDrill.Directory, "water-tools.png"));
        if (frame == 50) groups.ExitToolGroup();
    }

    internal static void Verify(BaseComponent building, string name)
    {
        var icon = building.GetComponent<LabeledEntitySpec>().Icon;
        var displayed = building.GetComponent<LabeledEntity>().Image;
        if (icon.Path != "Sprites/FireResponse/" + name || !displayed || displayed != icon.Asset ||
            displayed.rect.width != 256 || displayed.rect.height != 256)
            throw new InvalidDataException($"Unexpected {name} sprite path={icon.Path} image={displayed}");
        Debug.Log($"ICON verified {name} size={displayed.rect}");
    }
}
