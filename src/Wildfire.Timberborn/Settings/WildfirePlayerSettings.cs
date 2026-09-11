using Timberborn.SettingsSystem;

namespace Wildfire.Timberborn.Settings;

public sealed class WildfirePlayerSettings
{
    private readonly ISettings _store;
    private readonly WildfireReleaseSettings _settings;

    public WildfirePlayerSettings(ISettings store, WildfireReleaseSettings settings)
    {
        _store = store;
        _settings = settings;
    }

    public bool Enabled => _settings.IsWildfireEnabled;
    public int VisualIntensityPercent => _settings.GetSnapshot().VisualIntensityPercent;
    public void SetEnabled(bool enabled) =>
        _store.SetInt(WildfireReleaseSettings.WildfireEnabledKey, enabled ? 1 : 0);
    public void SetVisualIntensity(int percent) =>
        _store.SetInt(WildfireReleaseSettings.VisualIntensityPercentKey,
            Math.Clamp(percent, WildfireReleaseSettings.MinimumVisualIntensityPercent,
                WildfireReleaseSettings.MaximumVisualIntensityPercent));
}
