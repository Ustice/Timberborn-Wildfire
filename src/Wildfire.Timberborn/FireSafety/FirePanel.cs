using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

internal static class FirePanel
{
    public static VisualElement Section(string name)
    {
        var panel = new VisualElement { name = name };
        var style = panel.style;
        style.backgroundColor = (Color)new Color32(32, 50, 44, 255);
        style.paddingLeft = style.paddingRight = 10;
        style.paddingTop = style.paddingBottom = 6;
        style.marginTop = style.marginLeft = style.marginRight = 1;
        style.borderTopLeftRadius = style.borderTopRightRadius = 2;
        style.borderBottomLeftRadius = style.borderBottomRightRadius = 2;
        return panel;
    }

    public static Label Text()
    {
        var label = new Label();
        label.AddToClassList("entity-panel__text");
        label.style.whiteSpace = WhiteSpace.Normal;
        label.style.color = (Color)new Color32(235, 228, 207, 255);
        return label;
    }
}
