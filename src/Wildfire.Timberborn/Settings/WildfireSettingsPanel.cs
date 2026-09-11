using Timberborn.Localization;
using Timberborn.SettingsSystemUI;
using Timberborn.SingletonSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.Settings;

/// <summary>Adds player controls after the native settings box has loaded.</summary>
public sealed class WildfireSettingsPanel : IUpdatableSingleton, IUnloadableSingleton
{
    private readonly ISettingsController _controller;
    private readonly WildfirePlayerSettings _settings;
    private readonly ILoc _loc;
    private VisualElement? _section;
    private int _updates;

    public WildfireSettingsPanel(ISettingsController controller, WildfirePlayerSettings settings, ILoc loc)
    {
        _controller = controller;
        _settings = settings;
        _loc = loc;
    }

    public void UpdateSingleton()
    {
        if (_section is not null || ++_updates < 2) return;
        var content = _controller.GetPanel().Q<ScrollView>("Content") ??
            throw new InvalidOperationException("Timberborn settings content is unavailable.");
        _section = CreateSection(content);
        content.contentContainer.Insert(0, _section);
        Debug.Log("wildfire_player_settings_installed");
    }

    public void Unload() => _section?.RemoveFromHierarchy();

    private VisualElement CreateSection(ScrollView content)
    {
        var section = new VisualElement { name = "WildfireSettings" };
        section.style.marginBottom = 16;
        section.style.color = Color.white;
        section.style.fontSize = 16;
        var title = new Label("Wildfire");
        title.style.fontSize = 20;
        title.style.alignSelf = Align.Center;
        title.style.marginBottom = 8;
        section.Add(title);

        var enabled = new Toggle { text = _loc.T("Wildfire.Settings.Enabled") };
        CopyClasses(content.Q<Toggle>(), enabled);
        enabled.SetValueWithoutNotify(_settings.Enabled);
        enabled.RegisterValueChangedCallback(change => _settings.SetEnabled(change.newValue));
        section.Add(enabled);
        var help = new Label(_loc.T("Wildfire.Settings.EnabledHelp"));
        help.style.whiteSpace = WhiteSpace.Normal;
        help.style.marginTop = 5;
        help.style.marginBottom = 10;
        section.Add(help);

        var intensityLabel = new Label();
        var intensity = new SliderInt(WildfireReleaseSettings.MinimumVisualIntensityPercent,
            WildfireReleaseSettings.MaximumVisualIntensityPercent);
        CopyClasses(content.Q<SliderInt>(), intensity);
        intensity.SetValueWithoutNotify(_settings.VisualIntensityPercent);
        intensityLabel.text = _loc.T("Wildfire.Settings.Intensity", intensity.value);
        intensity.RegisterValueChangedCallback(change =>
        {
            _settings.SetVisualIntensity(change.newValue);
            intensityLabel.text = _loc.T("Wildfire.Settings.Intensity", _settings.VisualIntensityPercent);
        });
        intensity.style.height = 24;
        section.Add(intensityLabel);
        section.Add(intensity);
        return section;
    }

    private static void CopyClasses(VisualElement source, VisualElement target)
    {
        foreach (string className in source.GetClasses()) target.AddToClassList(className);
    }
}
