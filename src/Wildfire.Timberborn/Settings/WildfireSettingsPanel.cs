using Timberborn.Localization;
using Bindito.Core;
using Timberborn.SingletonSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.Settings;

/// <summary>Adds player controls after the native settings box has loaded.</summary>
public sealed class WildfireSettingsPanel : IUpdatableSingleton, IUnloadableSingleton
{
    private readonly IContainer _container;
    private readonly WildfirePlayerSettings _settings;
    private readonly ILoc _loc;
    private VisualElement? _section;
    private int _updates;

    public WildfireSettingsPanel(IContainer container, WildfirePlayerSettings settings, ILoc loc)
    {
        _container = container;
        _settings = settings;
        _loc = loc;
    }

    public void UpdateSingleton()
    {
        if (_section is not null || ++_updates < 2) return;
        var content = TimberbornSettingsPanelAccess.GetContent(_container);
        _section = CreateSection();
        content.contentContainer.Insert(0, _section);
        Debug.Log("wildfire_player_settings_installed");
    }

    public void Unload() => _section?.RemoveFromHierarchy();

    private VisualElement CreateSection()
    {
        var section = new VisualElement { name = "WildfireSettings" };
        section.style.marginBottom = 16;
        section.style.color = Color.white;
        section.style.fontSize = 16;
        var title = new Label("Wildfire");
        title.style.fontSize = 20;
        title.style.marginBottom = 8;
        section.Add(title);

        var enabled = new Toggle(_loc.T("Wildfire.Settings.Enabled"));
        enabled.AddToClassList("game-toggle");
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
}
