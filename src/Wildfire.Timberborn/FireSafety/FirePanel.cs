using Timberborn.CoreUI;
using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

internal static class FirePanel
{
    public static VisualElement Section(string name)
    {
        var panel = new NineSliceVisualElement { name = name };
        panel.AddToClassList("entity-sub-panel");
        panel.AddToClassList("bg-sub-box--green");
        return panel;
    }

    internal static Toggle AddToggle(VisualElement root, ILoc loc, string key)
    {
        var toggle = new Toggle { text = loc.T(key), name = key };
        toggle.AddToClassList("game-toggle");
        toggle.AddToClassList("entity-panel__text");
        toggle.AddToClassList("entity-panel__toggle");
        if (toggle.Q<Label>() is { } caption) caption.style.whiteSpace = WhiteSpace.Normal;
        root.Add(toggle);
        return toggle;
    }

    public static Label Text(string? name = null)
    {
        var label = new Label();
        if (name != null) label.name = name;
        label.AddToClassList("entity-panel__text");
        label.style.whiteSpace = WhiteSpace.Normal;
        return label;
    }

    public static Button ActionButton(string text, Action onClick) => new PanelButton(onClick) { text = text };

    // NineSliceButton is internal. Use Timberborn's public renderer behind
    // the caption so the game's style sheet also owns hover and press.
    private sealed class PanelButton : Button
    {
        private readonly NineSliceBackground _background = new();

        internal PanelButton(Action onClick) : base(onClick)
        {
            AddToClassList("entity-panel__text");
            AddToClassList("entity-fragment__button");
            AddToClassList("entity-fragment__button--green");
            RegisterCallback<CustomStyleResolvedEvent>(_ =>
            {
                _background.GetDataFromStyle(customStyle);
                MarkDirtyRepaint();
            });
            generateVisualContent = Draw + generateVisualContent;
        }

        private void Draw(MeshGenerationContext context) => _background.GenerateVisualContent(context, paddingRect);
    }

    // Compact map tabs use the current layer color to mark selection.
    public static Button LegendButton(string text, Action onClick)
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
}
