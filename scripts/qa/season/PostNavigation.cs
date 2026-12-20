using System.IO;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.SelectionSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Run against a paused settlement with one finished response post.
internal sealed class PostNavigation(HeatView view, EntitySelectionService selection)
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private VisualElement Legend => (VisualElement)typeof(HeatView).GetField("_legend", Private).GetValue(view);
    private float deadline;

    public void Show(bool visible) =>
        ((Toggle)typeof(HeatView).GetField("_toggle", Private).GetValue(view)).value = visible;

    public void OpenRisk()
    {
        Click(Legend.Q<Button>("WildfireLayerRisk"));
        deadline = Time.unscaledTime + 8;
    }

    public bool Visit(bool ready)
    {
        var button = Legend.Q<Button>(ready ? "WildfireFindWatch" : "WildfireFindCheck");
        var other = Legend.Q<Button>(ready ? "WildfireFindCheck" : "WildfireFindWatch");
        if (button == null || other == null) throw new InvalidDataException("Missing post controls");
        if (!button.enabledSelf || button.worldBound.width <= 0)
        {
            if (Time.unscaledTime > deadline) throw new InvalidDataException("No post for " + button.name);
            return false;
        }
        if (other.enabledSelf || !button.text.EndsWith("1") || !other.text.EndsWith("0"))
            throw new InvalidDataException("Wrong post counts");
        selection.Unselect();
        Click(button);
        deadline = Time.unscaledTime + 8;
        return true;
    }

    public bool Centered(BlockObject post, string group)
    {
        if (!selection.SelectedObject || selection.SelectedObject.GetComponent<BlockObject>() != post)
            throw new InvalidDataException("Post button missed the target for " + group);
        var position = selection.SelectedObject.CameraTargetPosition;
        var screen = Camera.main.WorldToViewportPoint(position);
        if (screen.z <= 0 || Mathf.Abs(screen.x - .5f) > .05f || Mathf.Abs(screen.y - .5f) > .05f)
        {
            if (Time.unscaledTime > deadline)
                throw new InvalidDataException($"Selected post off center {group} world={position} screen={screen}");
            return false;
        }
        Debug.Log($"POST_FOCUS {group} world={position} screen={screen}");
        return true;
    }

    private static void Click(Button button)
    {
        using var click = EventBase<NavigationSubmitEvent>.GetPooled();
        click.target = button;
        button.SendEvent(click);
    }
}
