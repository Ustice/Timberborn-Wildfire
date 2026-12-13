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

    public static Button ActionButton(string text, Action onClick)
    {
        var button = new Button(onClick) { text = text };
        button.style.height = 28;
        button.style.marginTop = 6; button.style.marginBottom = 4;
        button.style.backgroundColor = new Color(.07f, .27f, .25f);
        button.style.color = new Color(.93f, .89f, .73f);
        button.style.borderTopWidth = button.style.borderBottomWidth = 2;
        button.style.borderLeftWidth = button.style.borderRightWidth = 2;
        button.style.borderTopColor = button.style.borderBottomColor = new Color(.55f, .43f, .24f);
        button.style.borderLeftColor = button.style.borderRightColor = new Color(.55f, .43f, .24f);
        return button;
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
